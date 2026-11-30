using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Classes;
using URGuru.Api.Common;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Security;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Commerce.Domain;
using URGuru.Modules.Payouts.Domain;

namespace URGuru.Api.Payments;

public sealed record FinanceSummaryResponse(string Currency, DateTimeOffset? FromUtc, DateTimeOffset? ToUtc,
    int CompletedPayments, decimal PaymentsTotal, int PendingRefundRequests, decimal RefundsProcessedTotal,
    decimal CommissionEarned, decimal TeacherNetEarnings, decimal PayoutsProcessedTotal,
    decimal OutstandingTeacherPayable, bool LedgerBalanced);
public sealed record LedgerEntryResponse(Guid Id, Guid TransactionGroupId, string AccountCode, decimal DebitAmount,
    decimal CreditAmount, string Currency, string SourceType, Guid SourceId, DateTimeOffset CreatedAtUtc);
public sealed record AdminRefundRow(Guid Id, Guid OrderId, Guid PaymentId, string StudentName, string ClassTitle,
    decimal Amount, decimal PaidAmount, string Reason, string Status, DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ReviewedAtUtc, DateTimeOffset? ProcessedAtUtc, string? ExternalReference, string? InformationRequest);
public sealed record RefundDecisionRequest(string Decision, string Reason, decimal? ApprovedAmount);
public sealed record RecordRefundCompletionRequest(string ExternalReference, decimal Amount, DateTimeOffset RefundedAtUtc);
public sealed record RecordPayoutRequest(Guid TeacherProfileId, decimal Amount, string BankReference,
    DateTimeOffset? ProcessedAtUtc, string? Notes);
public sealed record AdminPayoutRow(Guid Id, Guid TeacherProfileId, string TeacherName, decimal Amount,
    string Currency, string Status, string? BankReference, DateTimeOffset? ProcessedAtUtc, DateTimeOffset CreatedAtUtc);
public sealed record AdminPaymentRow(Guid Id, Guid OrderId, string StudentName, string ClassTitle, string BatchName,
    decimal Amount, string Currency, string Provider, string Status, DateTimeOffset CreatedAtUtc,
    DateTimeOffset? VerifiedAtUtc, DateTimeOffset? FlaggedAtUtc, string? FlagReason, DateTimeOffset? ReconciledAtUtc);
public sealed record PaymentStatsResponse(int Total, int Completed, int Pending, int Failed, int Refunded,
    decimal CompletedAmount, int Flagged, int Unreconciled);
public sealed record RefundStatsResponse(int Total, int Requested, int Approved, int Processed, int Rejected,
    decimal OpenAmount, int InformationRequested);
public sealed record PayoutStatsResponse(int Processed, decimal ProcessedAmount, int TutorsWithBalance,
    decimal OutstandingBalance);
public sealed record TutorBalanceRow(Guid TutorId, string TutorCode, string TutorName, decimal EligibleNet,
    decimal PaidOut, decimal AvailableBalance);
public sealed record CreatePricingPolicyRequest(decimal HourlyRate, decimal CommissionPercentage,
    int MaximumBatchCapacity, DateTimeOffset? EffectiveFromUtc);
public sealed record PricingPolicyResponse(Guid Id, decimal HourlyRate, decimal CommissionPercentage,
    int MaximumBatchCapacity, DateTimeOffset EffectiveFromUtc, DateTimeOffset? EffectiveToUtc, bool IsActive,
    DateTimeOffset CreatedAtUtc);

public static class AdminFinanceEndpoints
{
    public static IEndpointRouteBuilder MapAdminFinanceEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/v1/admin").WithTags("Admin Finance").NoStore()
            .RequireAuthorization(AuthorizationPolicies.AdminOnly);
        admin.MapGet("/finance/summary", Summary).Produces<FinanceSummaryResponse>(200)
            .WithSummary("Admin finance summary");
        admin.MapGet("/finance/ledger", Ledger).Produces<PagedResult<LedgerEntryResponse>>(200)
            .WithSummary("View financial ledger").WithDescription("Read-only, append-only double-entry postings.");
        admin.MapGet("/payments/stats", PaymentStats).Produces<PaymentStatsResponse>(200).WithSummary("Payment counters");
        admin.MapGet("/refunds/stats", RefundStats).Produces<RefundStatsResponse>(200).WithSummary("Refund counters");
        admin.MapGet("/payouts/stats", PayoutStats).Produces<PayoutStatsResponse>(200).WithSummary("Payout counters");
        admin.MapGet("/payouts/balances", PayoutBalances).Produces<IReadOnlyList<TutorBalanceRow>>(200)
            .WithSummary("Tutors with an eligible unpaid balance");
        admin.MapGet("/payments", Payments).Produces<PagedResult<AdminPaymentRow>>(200)
            .WithSummary("List payments (admin)");
        admin.MapGet("/refunds", Refunds).Produces<PagedResult<AdminRefundRow>>(200)
            .WithSummary("List refund requests (admin)");
        admin.MapPost("/refunds/{refundId:guid}/decision", DecideRefund).Produces<RefundResponse>(200)
            .ProducesProblem(400).ProducesProblem(404).ProducesProblem(409).WithSummary("Approve/reject refund");
        admin.MapPost("/refunds/{refundId:guid}/record-completion", CompleteRefund).Produces<RefundResponse>(200)
            .ProducesProblem(400).ProducesProblem(404).ProducesProblem(409).WithSummary("Record completed refund");
        admin.MapGet("/payouts", Payouts).Produces<PagedResult<AdminPayoutRow>>(200)
            .WithSummary("List teacher payouts (admin)");
        admin.MapGet("/teachers/{teacherProfileId:guid}/earnings", TeacherEarnings)
            .Produces<EarningsSummaryResponse>(200).ProducesProblem(404).WithSummary("Teacher payout balance (admin)");
        admin.MapPost("/payouts", RecordPayout).Produces<PayoutResponse>(201).ProducesProblem(400)
            .ProducesProblem(404).ProducesProblem(409).WithSummary("Record manual teacher payout");
        admin.MapGet("/pricing-policies", Policies).Produces<IReadOnlyList<PricingPolicyResponse>>(200)
            .WithSummary("List platform pricing policies");
        admin.MapPost("/pricing-policies", CreatePolicy).Produces<PricingPolicyResponse>(201).ProducesProblem(400)
            .WithSummary("Set platform hourly rate and commission")
            .WithDescription("Creates a new active policy and closes the previous one. Existing orders keep their snapshot.");
        return app;
    }

    private static async Task<IResult> Summary(DateTimeOffset? from, DateTimeOffset? to, URGuruDbContext db,
        CancellationToken ct)
    {
        var payments = db.Payments.AsNoTracking().Where(p => p.Status == PaymentStatus.Completed ||
            p.Status == PaymentStatus.Refunded);
        var refunds = db.Refunds.AsNoTracking().Where(r => r.Status == RefundStatus.Processed);
        var earnings = db.TeacherEarnings.AsNoTracking().Where(e => e.Status != TeacherEarningStatus.Voided);
        var payouts = db.TeacherPayouts.AsNoTracking().Where(p => p.Status == TeacherPayoutStatus.Processed);
        if (from is not null)
        {
            payments = payments.Where(p => p.VerifiedAtUtc >= from);
            refunds = refunds.Where(r => r.ProcessedAtUtc >= from);
            earnings = earnings.Where(e => e.CalculatedAtUtc >= from);
            payouts = payouts.Where(p => p.ProcessedAtUtc >= from);
        }
        if (to is not null)
        {
            payments = payments.Where(p => p.VerifiedAtUtc < to);
            refunds = refunds.Where(r => r.ProcessedAtUtc < to);
            earnings = earnings.Where(e => e.CalculatedAtUtc < to);
            payouts = payouts.Where(p => p.ProcessedAtUtc < to);
        }
        // Ledger sums are client-evaluated: SQLite/InMemory providers differ on decimal aggregates.
        var ledger = await db.FinancialLedgerEntries.AsNoTracking()
            .Select(l => new { l.AccountCode, l.DebitAmount, l.CreditAmount }).ToListAsync(ct);
        var payable = ledger.Where(l => l.AccountCode == LedgerAccounts.TeacherPayable)
            .Sum(l => l.CreditAmount - l.DebitAmount);
        var paymentRows = await payments.Select(p => p.Amount).ToListAsync(ct);
        return Results.Ok(new FinanceSummaryResponse("LKR", from, to, paymentRows.Count, paymentRows.Sum(),
            await db.Refunds.CountAsync(r => r.Status == RefundStatus.Requested || r.Status == RefundStatus.InformationRequested || r.Status == RefundStatus.Approved, ct),
            (await refunds.Select(r => r.Amount).ToListAsync(ct)).Sum(),
            (await earnings.Select(e => e.CommissionAmount).ToListAsync(ct)).Sum(),
            (await earnings.Select(e => e.NetAmount).ToListAsync(ct)).Sum(),
            (await payouts.Select(p => p.Amount).ToListAsync(ct)).Sum(), payable,
            ledger.Sum(l => l.DebitAmount) == ledger.Sum(l => l.CreditAmount)));
    }

    private static async Task<IResult> Ledger(int? page, int? pageSize, string? sourceType, string? accountCode,
        DateTimeOffset? from, DateTimeOffset? to, URGuruDbContext db, CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        var query = db.FinancialLedgerEntries.AsNoTracking();
        if (ApiCommon.Clean(sourceType) is { } st) query = query.Where(l => l.SourceType == st);
        if (ApiCommon.Clean(accountCode) is { } ac) query = query.Where(l => l.AccountCode == ac);
        if (from is not null) query = query.Where(l => l.CreatedAtUtc >= from);
        if (to is not null) query = query.Where(l => l.CreatedAtUtc < to);
        return Results.Ok(await query.OrderByDescending(l => l.CreatedAtUtc).ThenBy(l => l.TransactionGroupId)
            .ThenBy(l => l.Id)
            .Select(l => new LedgerEntryResponse(l.Id, l.TransactionGroupId, l.AccountCode, l.DebitAmount,
                l.CreditAmount, l.CurrencyCode, l.SourceType, l.SourceId, l.CreatedAtUtc))
            .ToPagedAsync(p, size, ct));
    }

    private static async Task<IResult> Payments(int? page, int? pageSize, string? status, string? search, URGuruDbContext db,
        CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        var flaggedOnly = status == "Flagged";
        var unreconciledOnly = status == "Unreconciled";
        if (flaggedOnly || unreconciledOnly) status = null;
        if (!ApiCommon.TryParseEnum<PaymentStatus>(status, out var filter)) return ApiCommon.Problem(400, "Invalid status");
        var term = ApiCommon.Clean(search);
        var query = from pay in db.Payments.AsNoTracking()
                    join o in db.Orders.AsNoTracking() on pay.OrderId equals o.Id
                    join b in db.ClassBatches.AsNoTracking() on o.BatchId equals b.Id
                    join sp in db.StudentProfiles.AsNoTracking() on o.StudentId equals sp.Id
                    join u in db.Users.AsNoTracking() on sp.UserId equals u.Id
                    where (filter == null || pay.Status == filter) && (!flaggedOnly || pay.FlaggedAtUtc != null) &&
                        (!unreconciledOnly || (pay.Status == PaymentStatus.Completed && pay.ReconciledAtUtc == null)) &&
                        (term == null || u.FullName.Contains(term) ||
                        b.ClassOffering.Title.Contains(term) || pay.ProviderTransactionId.Contains(term))
                    orderby pay.CreatedAtUtc descending, pay.Id
                    select new AdminPaymentRow(pay.Id, o.Id, u.FullName, b.ClassOffering.Title, b.BatchName,
                        pay.Amount, pay.CurrencyCode, pay.ProviderName, pay.Status.ToString(), pay.CreatedAtUtc,
                        pay.VerifiedAtUtc, pay.FlaggedAtUtc, pay.FlagReason, pay.ReconciledAtUtc);
        return Results.Ok(await query.ToPagedAsync(p, size, ct));
    }

    private static async Task<IResult> Refunds(int? page, int? pageSize, string? status, string? search, URGuruDbContext db,
        CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        if (!ApiCommon.TryParseEnum<RefundStatus>(status, out var filter)) return ApiCommon.Problem(400, "Invalid status");
        var term = ApiCommon.Clean(search);
        var query = from r in db.Refunds.AsNoTracking()
                    join o in db.Orders.AsNoTracking() on r.OrderId equals o.Id
                    join pay in db.Payments.AsNoTracking() on r.PaymentId equals pay.Id
                    join b in db.ClassBatches.AsNoTracking() on o.BatchId equals b.Id
                    join u in db.Users.AsNoTracking() on r.RequestedByUserId equals u.Id
                    where (filter == null || r.Status == filter) && (term == null || u.FullName.Contains(term) ||
                        b.ClassOffering.Title.Contains(term) || r.Reason.Contains(term) || r.ExternalReference!.Contains(term))
                    orderby r.CreatedAtUtc descending, r.Id
                    select new AdminRefundRow(r.Id, r.OrderId, r.PaymentId, u.FullName, b.ClassOffering.Title,
                        r.Amount, pay.Amount, r.Reason, r.Status.ToString(), r.CreatedAtUtc, r.ReviewedAtUtc,
                        r.ProcessedAtUtc, r.ExternalReference, r.InformationRequest);
        return Results.Ok(await query.ToPagedAsync(p, size, ct));
    }

    private static async Task<IResult> DecideRefund(Guid refundId, RefundDecisionRequest request,
        ClaimsPrincipal principal, URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        var reason = ApiCommon.Clean(request.Reason);
        if (request.Decision is not ("Approve" or "Reject") || reason is null || reason.Length > 1000)
            return ApiCommon.Problem(400, "Invalid decision", "Decision must be Approve or Reject with a reason (max 1000).");
        var refund = await db.Refunds.SingleOrDefaultAsync(r => r.Id == refundId, ct);
        if (refund is null) return ApiCommon.NotFound("Refund");
        if (refund.Status is not (RefundStatus.Requested or RefundStatus.InformationRequested))
            return ApiCommon.Problem(409, "Already decided", $"Refund is {refund.Status}.");
        var before = PaymentEndpoints.ToRefund(refund);
        if (request.Decision == "Approve" && request.ApprovedAmount is { } approved)
        {
            if (approved <= 0 || approved > refund.Amount || decimal.Round(approved, 2) != approved)
                return ApiCommon.Problem(400, "Invalid amount", "Approved amount must be positive and not exceed the request.");
            refund.Amount = approved;
        }
        var now = time.GetUtcNow();
        refund.Status = request.Decision == "Approve" ? RefundStatus.Approved : RefundStatus.Rejected;
        refund.ReviewedByAdminId = principal.UserId();
        refund.ReviewedAtUtc = now;
        db.Notify(refund.RequestedByUserId, $"Refund{refund.Status}", $"Refund request {refund.Status.ToString().ToLowerInvariant()}",
            request.Decision == "Approve"
                ? $"Your refund of LKR {refund.Amount:0.00} was approved and will be processed manually."
                : $"Your refund request was rejected. Reason: {reason}", "Refund", refund.Id, now);
        db.Audit(principal.UserId(), $"Refund{refund.Status}", "Refund", refund.Id, reason, before,
            PaymentEndpoints.ToRefund(refund), now);
        await db.SaveChangesAsync(ct);
        return Results.Ok(PaymentEndpoints.ToRefund(refund));
    }

    private static async Task<IResult> CompleteRefund(Guid refundId, RecordRefundCompletionRequest request,
        ClaimsPrincipal principal, URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        var reference = ApiCommon.Clean(request.ExternalReference);
        if (reference is null || reference.Length > 200)
            return ApiCommon.Problem(400, "Reference required", "External refund reference (max 200) is required.");
        var refund = await db.Refunds.Include(r => r.Order).Include(r => r.Payment)
            .SingleOrDefaultAsync(r => r.Id == refundId, ct);
        if (refund is null) return ApiCommon.NotFound("Refund");
        if (refund.Status != RefundStatus.Approved)
            return ApiCommon.Problem(409, "Not approved", $"Only approved refunds can be completed (status {refund.Status}).");
        if (request.Amount <= 0 || request.Amount > refund.Amount || decimal.Round(request.Amount, 2) != request.Amount)
            return ApiCommon.Problem(400, "Invalid amount", $"Amount must be between 0.01 and {refund.Amount:0.00}.");
        var now = time.GetUtcNow();
        if (request.RefundedAtUtc > now.AddMinutes(5))
            return ApiCommon.Problem(400, "Invalid date", "Refund date cannot be in the future.");

        var before = PaymentEndpoints.ToRefund(refund);
        refund.Amount = request.Amount;
        refund.Status = RefundStatus.Processed;
        refund.ExternalReference = reference;
        refund.ProcessedAtUtc = request.RefundedAtUtc;

        var order = refund.Order;
        var payment = refund.Payment;
        var processed = await db.Refunds.Where(r => r.PaymentId == payment.Id && r.Status == RefundStatus.Processed &&
            r.Id != refund.Id).SumAsync(r => (decimal?)r.Amount, ct) ?? 0m;
        var fullyRefunded = processed + refund.Amount >= payment.Amount;

        // Reverse teacher/platform shares proportionally.
        var earning = await db.TeacherEarnings.SingleOrDefaultAsync(e => e.OrderId == order.Id &&
            e.Status != TeacherEarningStatus.Voided, ct);
        decimal teacherShare = 0, commissionShare = refund.Amount;
        if (earning is not null && order.Amount > 0)
        {
            teacherShare = Math.Round(refund.Amount * earning.NetAmount / order.Amount, 2, MidpointRounding.AwayFromZero);
            teacherShare = Math.Min(teacherShare, earning.NetAmount);
            commissionShare = Math.Min(refund.Amount - teacherShare, earning.CommissionAmount);
            teacherShare = refund.Amount - commissionShare;
            earning.NetAmount -= teacherShare;
            earning.CommissionAmount -= commissionShare;
            earning.GrossAmount -= refund.Amount;
            if (fullyRefunded) earning.Status = TeacherEarningStatus.Voided;
        }
        db.Post("Refund", refund.Id, now,
            (LedgerAccounts.TeacherPayable, teacherShare, 0),
            (LedgerAccounts.PlatformCommission, commissionShare, 0),
            (LedgerAccounts.GatewayClearing, 0, refund.Amount));

        if (fullyRefunded)
        {
            payment.Status = PaymentStatus.Refunded;
            order.Status = OrderStatus.Refunded;
            foreach (var enrollment in await db.Enrollments.Where(e => e.OrderId == order.Id &&
                         e.Status == EnrollmentStatus.Active).ToListAsync(ct))
            {
                enrollment.Status = EnrollmentStatus.Refunded;
                enrollment.AccessEndsAtUtc = now;
                enrollment.UpdatedAtUtc = now;
            }
            foreach (var hold in await db.BatchSeatReservations.Where(r => r.OrderId == order.Id).ToListAsync(ct))
                hold.Status = SeatReservationStatus.Cancelled;
        }
        db.Notify(refund.RequestedByUserId, "RefundProcessed", "Refund completed",
            $"LKR {refund.Amount:0.00} was refunded (reference {reference}).", "Refund", refund.Id, now);
        db.Audit(principal.UserId(), "RefundProcessed", "Refund", refund.Id,
            $"Manual refund recorded with reference {reference}.", before, PaymentEndpoints.ToRefund(refund), now);
        await db.SaveChangesAsync(ct);
        return Results.Ok(PaymentEndpoints.ToRefund(refund));
    }

    private static async Task<IResult> Payouts(int? page, int? pageSize, Guid? teacherProfileId, string? search, URGuruDbContext db,
        CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        var term = ApiCommon.Clean(search);
        var query = from x in db.TeacherPayouts.AsNoTracking()
                    join t in db.TeacherProfiles.AsNoTracking() on x.TeacherProfileId equals t.Id
                    join u in db.Users.AsNoTracking() on t.UserId equals u.Id
                    where (teacherProfileId == null || x.TeacherProfileId == teacherProfileId) &&
                        (term == null || u.FullName.Contains(term) || t.TeacherCode.Contains(term) || x.BankReference!.Contains(term))
                    orderby x.CreatedAtUtc descending, x.Id
                    select new AdminPayoutRow(x.Id, x.TeacherProfileId, u.FullName, x.Amount, x.CurrencyCode,
                        x.Status.ToString(), x.BankReference, x.ProcessedAtUtc, x.CreatedAtUtc);
        return Results.Ok(await query.ToPagedAsync(p, size, ct));
    }

    private static async Task<IResult> PaymentStats(URGuruDbContext db, CancellationToken ct)
    {
        var rows = await db.Payments.AsNoTracking()
            .Select(p => new { p.Status, p.Amount, Flagged = p.FlaggedAtUtc != null, Reconciled = p.ReconciledAtUtc != null }).ToListAsync(ct);
        return Results.Ok(new PaymentStatsResponse(rows.Count, rows.Count(r => r.Status == PaymentStatus.Completed),
            rows.Count(r => r.Status == PaymentStatus.Pending), rows.Count(r => r.Status == PaymentStatus.Failed),
            rows.Count(r => r.Status == PaymentStatus.Refunded),
            rows.Where(r => r.Status == PaymentStatus.Completed).Sum(r => r.Amount), rows.Count(r => r.Flagged),
            rows.Count(r => r.Status == PaymentStatus.Completed && !r.Reconciled)));
    }

    private static async Task<IResult> RefundStats(URGuruDbContext db, CancellationToken ct)
    {
        var rows = await db.Refunds.AsNoTracking().Select(r => new { r.Status, r.Amount }).ToListAsync(ct);
        return Results.Ok(new RefundStatsResponse(rows.Count, rows.Count(r => r.Status == RefundStatus.Requested),
            rows.Count(r => r.Status == RefundStatus.Approved), rows.Count(r => r.Status == RefundStatus.Processed),
            rows.Count(r => r.Status == RefundStatus.Rejected),
            rows.Where(r => r.Status is RefundStatus.Requested or RefundStatus.InformationRequested or RefundStatus.Approved).Sum(r => r.Amount),
            rows.Count(r => r.Status == RefundStatus.InformationRequested)));
    }

    private static async Task<IResult> PayoutStats(URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        var payouts = await db.TeacherPayouts.AsNoTracking().Where(p => p.Status == TeacherPayoutStatus.Processed)
            .Select(p => p.Amount).ToListAsync(ct);
        var balances = await BalancesAsync(db, time.GetUtcNow(), ct);
        return Results.Ok(new PayoutStatsResponse(payouts.Count, payouts.Sum(), balances.Count,
            balances.Sum(b => b.AvailableBalance)));
    }

    /// <summary>Tutors whose eligible earnings exceed what has been paid out (candidates for a manual payout).</summary>
    private static async Task<List<TutorBalanceRow>> BalancesAsync(URGuruDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        var tutors = await (from t in db.TeacherProfiles.AsNoTracking()
                            join u in db.Users.AsNoTracking() on t.UserId equals u.Id
                            where db.TeacherEarnings.Any(e => e.TeacherProfileId == t.Id)
                            select new { t.Id, t.TeacherCode, u.FullName }).ToListAsync(ct);
        var rows = new List<TutorBalanceRow>();
        foreach (var t in tutors)
        {
            var earnings = await PaymentEndpoints.EarningsForAsync(db, t.Id, now, ct);
            if (earnings.AvailableBalance > 0)
                rows.Add(new TutorBalanceRow(t.Id, t.TeacherCode, t.FullName, earnings.EligibleNetAmount,
                    earnings.PaidOutAmount, earnings.AvailableBalance));
        }
        return rows.OrderByDescending(r => r.AvailableBalance).ToList();
    }

    private static async Task<IResult> PayoutBalances(URGuruDbContext db, TimeProvider time, CancellationToken ct) =>
        Results.Ok(await BalancesAsync(db, time.GetUtcNow(), ct));

    private static async Task<IResult> TeacherEarnings(Guid teacherProfileId, URGuruDbContext db, TimeProvider time,
        CancellationToken ct)
    {
        if (!await db.TeacherProfiles.AnyAsync(t => t.Id == teacherProfileId, ct)) return ApiCommon.NotFound("Teacher");
        return Results.Ok(await PaymentEndpoints.EarningsForAsync(db, teacherProfileId, time.GetUtcNow(), ct));
    }

    private static async Task<IResult> RecordPayout(RecordPayoutRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        var reference = ApiCommon.Clean(request.BankReference);
        if (reference is null || reference.Length > 200 || request.Notes?.Length > 1000)
            return ApiCommon.Problem(400, "Bank reference required", "Bank reference (max 200) is required.");
        if (request.Amount <= 0 || decimal.Round(request.Amount, 2) != request.Amount)
            return ApiCommon.Problem(400, "Invalid amount", "Amount must be positive with at most 2 decimals.");
        var teacher = await db.TeacherProfiles.SingleOrDefaultAsync(t => t.Id == request.TeacherProfileId, ct);
        if (teacher is null) return ApiCommon.NotFound("Teacher");
        var now = time.GetUtcNow();
        var processedAt = request.ProcessedAtUtc ?? now;
        if (processedAt > now.AddMinutes(5))
            return ApiCommon.Problem(400, "Invalid date", "Payout date cannot be in the future.");
        var balance = await PaymentEndpoints.EarningsForAsync(db, teacher.Id, now, ct);
        if (request.Amount > balance.AvailableBalance)
            return ApiCommon.Problem(409, "Exceeds balance",
                $"Amount exceeds the eligible unpaid balance of LKR {balance.AvailableBalance:0.00}.");

        var actor = principal.UserId();
        var payout = new TeacherPayout
        {
            Id = Guid.NewGuid(), TeacherProfileId = teacher.Id, Amount = request.Amount, CurrencyCode = "LKR",
            Status = TeacherPayoutStatus.Processed, ApprovedByAdminId = actor, ProcessedByAdminId = actor,
            BankReference = reference, ProcessedAtUtc = processedAt, CreatedAtUtc = now
        };
        db.TeacherPayouts.Add(payout);
        // Mark fully covered eligible earnings as paid out, oldest first (informational status).
        var eligibleBatchIds = balance.Batches.Where(b => b.EligibleForPayout).Select(b => b.BatchId).ToList();
        var remaining = balance.PaidOutAmount + request.Amount;
        foreach (var earning in await db.TeacherEarnings.Where(e => e.TeacherProfileId == teacher.Id &&
                         eligibleBatchIds.Contains(e.BatchId) && e.Status != TeacherEarningStatus.Voided)
                     .OrderBy(e => e.CalculatedAtUtc).ToListAsync(ct))
        {
            if (remaining < earning.NetAmount) break;
            remaining -= earning.NetAmount;
            earning.Status = TeacherEarningStatus.PaidOut;
        }
        db.Post("Payout", payout.Id, now, (LedgerAccounts.TeacherPayable, request.Amount, 0),
            (LedgerAccounts.Bank, 0, request.Amount));
        db.Notify(teacher.UserId, "PayoutProcessed", "Payout sent",
            $"LKR {request.Amount:0.00} was transferred to your bank account (reference {reference}).",
            "TeacherPayout", payout.Id, now);
        db.Audit(actor, "PayoutRecorded", "TeacherPayout", payout.Id,
            ApiCommon.Clean(request.Notes) ?? $"Manual payout recorded with reference {reference}.",
            after: PaymentEndpoints.ToPayout(payout), at: now);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/admin/payouts/{payout.Id}", PaymentEndpoints.ToPayout(payout));
    }

    private static PricingPolicyResponse ToPolicy(PricingPolicy p) => new(p.Id, p.HourlyRate, p.CommissionPercentage,
        p.MaximumBatchCapacity, p.EffectiveFromUtc, p.EffectiveToUtc, p.IsActive, p.CreatedAtUtc);

    private static async Task<IResult> Policies(URGuruDbContext db, CancellationToken ct) =>
        Results.Ok((await db.PricingPolicies.AsNoTracking().OrderByDescending(p => p.EffectiveFromUtc)
            .Take(100).ToListAsync(ct)).Select(ToPolicy).ToList());

    private static async Task<IResult> CreatePolicy(CreatePricingPolicyRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (request.HourlyRate <= 0 || request.HourlyRate > 1_000_000 || decimal.Round(request.HourlyRate, 2) != request.HourlyRate ||
            request.CommissionPercentage is < 0 or > 100 || request.MaximumBatchCapacity is < 1 or > 20)
            return ApiCommon.Problem(400, "Invalid policy",
                "Hourly rate must be positive, commission 0-100%, and maximum capacity between 1 and 20.");
        var now = time.GetUtcNow();
        var from = request.EffectiveFromUtc ?? now;
        if (from < now.AddMinutes(-5)) return ApiCommon.Problem(400, "Invalid date", "Policies cannot be backdated.");
        foreach (var current in await db.PricingPolicies.Where(p => p.IsActive &&
                     (p.EffectiveToUtc == null || p.EffectiveToUtc > from)).ToListAsync(ct))
        {
            if (current.EffectiveFromUtc >= from) current.IsActive = false;
            else current.EffectiveToUtc = from;
        }
        var policy = new PricingPolicy
        {
            Id = Guid.NewGuid(), HourlyRate = request.HourlyRate, CommissionPercentage = request.CommissionPercentage,
            MaximumBatchCapacity = request.MaximumBatchCapacity, EffectiveFromUtc = from, IsActive = true,
            CreatedByAdminId = principal.UserId() ?? Guid.Empty, CreatedAtUtc = now
        };
        db.PricingPolicies.Add(policy);
        db.Audit(principal.UserId(), "PricingPolicyCreated", "PricingPolicy", policy.Id,
            $"Hourly rate {policy.HourlyRate:0.00}, commission {policy.CommissionPercentage}%.", after: ToPolicy(policy), at: now);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/admin/pricing-policies/{policy.Id}", ToPolicy(policy));
    }
}
