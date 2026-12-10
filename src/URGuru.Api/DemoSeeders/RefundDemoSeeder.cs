using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Commerce.Domain;

namespace URGuru.Api.DemoSeeders;

public sealed class RefundDemoSeeder(URGuruDbContext db)
{
    public async Task SeedAsync(DemoSeedContext ctx)
    {
        if (!ctx.Options.EnablePaymentData)
        {
            return;
        }

        var ct = ctx.CancellationToken;
        var now = ctx.ReferenceNowUtc;
        var primaryAdminId = ctx.Admins.FirstOrDefault()?.Id;
        var targetCount = Math.Clamp(ctx.Options.RefundCount, 0, 20);
        if (targetCount == 0)
        {
            return;
        }

        // Check already-seeded refunds first so repeated runs remain strictly idempotent
        var existingRefunds = await db.Refunds.OrderBy(r => r.CreatedAtUtc).ThenBy(r => r.Id).ToListAsync(ct);
        var existingByOrderId = existingRefunds.ToDictionary(r => r.OrderId);

        // Preserve student.demo@example.com's active enrollments intact; pick deterministic orders (including already-refunded ones)
        var primaryStudentId = ctx.Students.Count > 0 ? ctx.Students[0].Profile.Id : (Guid?)null;
        var candidateOrders = ctx.Orders
            .Where(o => (o.Status == OrderStatus.Paid || (o.Status == OrderStatus.Refunded && existingByOrderId.ContainsKey(o.Id))) &&
                        o.StudentId != primaryStudentId)
            .OrderBy(o => o.CreatedAtUtc)
            .ThenBy(o => o.Id)
            .Take(targetCount)
            .ToList();

        if (candidateOrders.Count == 0)
        {
            return;
        }

        var studentUserByProfile = ctx.Students.ToDictionary(s => s.Profile.Id, s => s.User.Id);
        var paymentByOrder = ctx.Payments.ToDictionary(p => p.OrderId);
        var enrollmentByOrder = ctx.Enrollments
            .Where(e => e.OrderId.HasValue)
            .GroupBy(e => e.OrderId!.Value)
            .ToDictionary(g => g.Key, g => g.First());

        var scenarios = new[]
        {
            (RefundStatus.Processed, "Schedule conflict with school practical hours.", "Verified full refund processed externally."),
            (RefundStatus.Processed, "Duplicate course enrollment requested within 24 hours.", "Approved and settled to student card."),
            (RefundStatus.Approved, "Switched from Tamil medium to English medium batch.", "Approved by Finance Admin; awaiting external transfer."),
            (RefundStatus.Requested, "Requested stream change before batch attendance started.", (string?)null),
            (RefundStatus.Rejected, "Refund requested after attending majority of live sessions.", "Rejected under demo attendance threshold policy.")
        };

        for (var i = 0; i < candidateOrders.Count; i++)
        {
            var order = candidateOrders[i];
            if (!paymentByOrder.TryGetValue(order.Id, out var payment)) continue;
            if (!studentUserByProfile.TryGetValue(order.StudentId, out var requesterUserId)) continue;

            var refundId = DemoSeedConstants.GuidFor($"refund:{order.Id:N}");
            var existing = await db.Refunds.FirstOrDefaultAsync(r => r.Id == refundId, ct);
            if (existing is not null)
            {
                ctx.Refunds.Add(existing);
                ctx.Track("Refunds", existing.Id, false);
                continue;
            }

            var (status, reqReason, reviewReason) = scenarios[i % scenarios.Length];
            var createdAt = order.PaidAtUtc?.AddDays(1) ?? now.AddDays(-10);

            var refund = new Refund
            {
                Id = refundId,
                OrderId = order.Id,
                PaymentId = payment.Id,
                RequestedByUserId = requesterUserId,
                Reason = reqReason,
                Amount = order.Amount,
                Status = status,
                ReviewedByAdminId = status == RefundStatus.Requested ? null : primaryAdminId,
                ReviewedAtUtc = status == RefundStatus.Requested ? null : createdAt.AddHours(6),
                ReviewReason = reviewReason,
                ProcessedAtUtc = status == RefundStatus.Processed ? createdAt.AddDays(1) : null,
                ExternalReference = status == RefundStatus.Processed ? $"PH-REF-DEMO-{i + 1:D4}" : null,
                ActualRefundedAmount = status == RefundStatus.Processed ? order.Amount : null,
                CurrencyCode = status == RefundStatus.Processed ? "LKR" : null,
                CompletedAtUtc = status == RefundStatus.Processed ? createdAt.AddDays(1) : null,
                CompletedByAdminId = status == RefundStatus.Processed ? primaryAdminId : null,
                CreatedAtUtc = createdAt
            };

            if (status == RefundStatus.Processed)
            {
                order.Status = OrderStatus.Refunded;
                payment.Status = PaymentStatus.Refunded;
                payment.UpdatedAtUtc = refund.CompletedAtUtc;
                if (enrollmentByOrder.TryGetValue(order.Id, out var enrollment))
                {
                    enrollment.Status = EnrollmentStatus.Refunded;
                    enrollment.UpdatedAtUtc = refund.CompletedAtUtc;
                }
            }

            db.Refunds.Add(refund);
            ctx.Refunds.Add(refund);
            ctx.Track("Refunds", refund.Id, true);
        }

        await db.SaveChangesAsync(ct);
    }
}
