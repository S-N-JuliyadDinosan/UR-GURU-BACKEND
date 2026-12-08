using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.Modules.Commerce.Domain;
using URGuru.Modules.Payouts.Domain;

namespace URGuru.Api.DemoSeeders;

public sealed class EarningsDemoSeeder(URGuruDbContext db)
{
    public async Task SeedAsync(DemoSeedContext ctx)
    {
        if (!ctx.Options.EnablePaymentData)
        {
            return;
        }

        var ct = ctx.CancellationToken;
        var commissionPct = ctx.ActivePricingPolicy?.CommissionPercentage ?? 15.00m;

        var offeringsById = ctx.Offerings.ToDictionary(o => o.Id);
        var batchesById = ctx.Batches.ToDictionary(b => b.Id);
        var paymentsByOrderId = ctx.Payments.ToDictionary(p => p.OrderId);
        var refundsByOrderId = ctx.Refunds.ToDictionary(r => r.OrderId);

        var targetEarningsCount = Math.Clamp(ctx.Options.EarningCount, 1, 200);
        var eligibleOrders = ctx.Orders
            .Where(o => o.Status is OrderStatus.Paid or OrderStatus.Refunded)
            .ToList();

        var seededEarningsCount = 0;
        var idx = 0;

        foreach (var order in eligibleOrders)
        {
            idx++;
            if (!batchesById.TryGetValue(order.BatchId, out var batch)) continue;
            if (!offeringsById.TryGetValue(batch.ClassOfferingId, out var offering)) continue;
            if (!paymentsByOrderId.TryGetValue(order.Id, out var payment)) continue;

            // Ledger group 1: Cash Clearing -> Tuition GMV Liability for every paid/refunded payment
            var payGroupId = DemoSeedConstants.GuidFor($"ledger-pay-group:{payment.Id:N}");
            if (!await db.FinancialLedgerEntries.AnyAsync(l => l.TransactionGroupId == payGroupId, ct))
            {
                var payAt = payment.VerifiedAtUtc ?? payment.CreatedAtUtc;
                AddBalancedPair(
                    ctx,
                    payGroupId,
                    relatedGroupId: null,
                    orderId: order.Id,
                    sourceType: "Payment",
                    sourceId: payment.Id,
                    debitAccount: "CASH_CLEARING",
                    creditAccount: "TUITION_GMV_LIABILITY",
                    amount: order.Amount,
                    description: $"Demo tuition payment verified ({payment.ProviderTransactionId}).",
                    createdAt: payAt);
            }

            // Refund ledger group if processed
            if (refundsByOrderId.TryGetValue(order.Id, out var refund) && refund.Status == RefundStatus.Processed)
            {
                var refGroupId = DemoSeedConstants.GuidFor($"ledger-refund-group:{refund.Id:N}");
                if (!await db.FinancialLedgerEntries.AnyAsync(l => l.TransactionGroupId == refGroupId, ct))
                {
                    AddBalancedPair(
                        ctx,
                        refGroupId,
                        relatedGroupId: payGroupId,
                        orderId: order.Id,
                        sourceType: "Refund",
                        sourceId: refund.Id,
                        debitAccount: "REFUND_PAYABLE",
                        creditAccount: "CASH_CLEARING",
                        amount: refund.ActualRefundedAmount ?? refund.Amount,
                        description: $"Demo refund settled ({refund.ExternalReference}).",
                        createdAt: refund.CompletedAtUtc ?? refund.CreatedAtUtc);
                }
            }

            if (seededEarningsCount >= targetEarningsCount)
            {
                continue;
            }

            var earningId = DemoSeedConstants.GuidFor($"teacher-earning:{order.Id:N}");
            var existingEarning = await db.TeacherEarnings.FirstOrDefaultAsync(e => e.Id == earningId, ct);
            if (existingEarning is null)
            {
                var hasActiveOrProcessedRefund = refundsByOrderId.TryGetValue(order.Id, out var r) &&
                                                 r.Status is RefundStatus.Requested or RefundStatus.Approved or RefundStatus.Processed;
                var gross = order.SubtotalAmount;
                var commission = decimal.Round(gross * commissionPct / 100m, 2, MidpointRounding.AwayFromZero);
                var net = gross - commission;

                var earningStatus = order.Status == OrderStatus.Refunded
                    ? TeacherEarningStatus.Voided
                    : hasActiveOrProcessedRefund
                        ? TeacherEarningStatus.Accrued
                        : idx % 5 == 0
                            ? TeacherEarningStatus.Accrued
                            : TeacherEarningStatus.EligibleForPayout;

                var earning = new TeacherEarning
                {
                    Id = earningId,
                    TeacherProfileId = offering.TeacherProfileId,
                    BatchId = batch.Id,
                    OrderId = order.Id,
                    EligibleCompletedHours = order.BillableHoursSnapshot,
                    GrossAmount = gross,
                    CommissionAmount = commission,
                    NetAmount = net,
                    Status = earningStatus,
                    CalculatedAtUtc = order.PaidAtUtc ?? order.CreatedAtUtc
                };

                db.TeacherEarnings.Add(earning);
                ctx.Track("TeacherEarnings", earning.Id, true);

                var commGroupId = DemoSeedConstants.GuidFor($"ledger-comm-group:{earning.Id:N}");
                if (!await db.FinancialLedgerEntries.AnyAsync(l => l.TransactionGroupId == commGroupId, ct))
                {
                    var ts = earning.CalculatedAtUtc;
                    var e1 = new FinancialLedgerEntry
                    {
                        Id = DemoSeedConstants.GuidFor($"ledger:{commGroupId:N}:1"),
                        TransactionGroupId = commGroupId,
                        RelatedTransactionGroupId = payGroupId,
                        RelatedOrderId = order.Id,
                        EntryType = FinancialEntryType.Debit,
                        AccountCode = "TUITION_GMV_LIABILITY",
                        DebitAmount = gross,
                        CreditAmount = 0m,
                        CurrencyCode = "LKR",
                        SourceType = "CommissionAllocation",
                        SourceId = earning.Id,
                        Description = "Allocate verified tuition GMV to commission and teacher payable.",
                        CreatedAtUtc = ts
                    };
                    var e2 = new FinancialLedgerEntry
                    {
                        Id = DemoSeedConstants.GuidFor($"ledger:{commGroupId:N}:2"),
                        TransactionGroupId = commGroupId,
                        RelatedTransactionGroupId = payGroupId,
                        RelatedOrderId = order.Id,
                        EntryType = FinancialEntryType.Credit,
                        AccountCode = "PLATFORM_COMMISSION_REVENUE",
                        DebitAmount = 0m,
                        CreditAmount = commission,
                        CurrencyCode = "LKR",
                        SourceType = "CommissionAllocation",
                        SourceId = earning.Id,
                        Description = $"Recognize {commissionPct:0.##}% platform commission.",
                        CreatedAtUtc = ts
                    };
                    var e3 = new FinancialLedgerEntry
                    {
                        Id = DemoSeedConstants.GuidFor($"ledger:{commGroupId:N}:3"),
                        TransactionGroupId = commGroupId,
                        RelatedTransactionGroupId = payGroupId,
                        RelatedOrderId = order.Id,
                        EntryType = FinancialEntryType.Credit,
                        AccountCode = "TEACHER_EARNINGS_PAYABLE",
                        DebitAmount = 0m,
                        CreditAmount = net,
                        CurrencyCode = "LKR",
                        SourceType = "CommissionAllocation",
                        SourceId = earning.Id,
                        Description = "Credit net payable teacher earnings.",
                        CreatedAtUtc = ts
                    };

                    db.FinancialLedgerEntries.AddRange(e1, e2, e3);
                    ctx.Track("FinancialLedgerEntries", e1.Id, true);
                    ctx.Track("FinancialLedgerEntries", e2.Id, true);
                    ctx.Track("FinancialLedgerEntries", e3.Id, true);
                }
            }
            else
            {
                ctx.Track("TeacherEarnings", existingEarning.Id, false);
            }

            seededEarningsCount++;
        }

        await db.SaveChangesAsync(ct);
    }

    private void AddBalancedPair(
        DemoSeedContext ctx,
        Guid groupId,
        Guid? relatedGroupId,
        Guid orderId,
        string sourceType,
        Guid sourceId,
        string debitAccount,
        string creditAccount,
        decimal amount,
        string description,
        DateTimeOffset createdAt)
    {
        var debit = new FinancialLedgerEntry
        {
            Id = DemoSeedConstants.GuidFor($"ledger:{groupId:N}:dr"),
            TransactionGroupId = groupId,
            RelatedTransactionGroupId = relatedGroupId,
            RelatedOrderId = orderId,
            EntryType = FinancialEntryType.Debit,
            AccountCode = debitAccount,
            DebitAmount = amount,
            CreditAmount = 0m,
            CurrencyCode = "LKR",
            SourceType = sourceType,
            SourceId = sourceId,
            Description = description,
            CreatedAtUtc = createdAt
        };
        var credit = new FinancialLedgerEntry
        {
            Id = DemoSeedConstants.GuidFor($"ledger:{groupId:N}:cr"),
            TransactionGroupId = groupId,
            RelatedTransactionGroupId = relatedGroupId,
            RelatedOrderId = orderId,
            EntryType = FinancialEntryType.Credit,
            AccountCode = creditAccount,
            DebitAmount = 0m,
            CreditAmount = amount,
            CurrencyCode = "LKR",
            SourceType = sourceType,
            SourceId = sourceId,
            Description = description,
            CreatedAtUtc = createdAt
        };

        db.FinancialLedgerEntries.AddRange(debit, credit);
        ctx.Track("FinancialLedgerEntries", debit.Id, true);
        ctx.Track("FinancialLedgerEntries", credit.Id, true);
    }
}
