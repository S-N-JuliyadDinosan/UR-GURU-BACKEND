using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.Modules.Payouts.Domain;

namespace URGuru.Api.DemoSeeders;

public sealed class PayoutDemoSeeder(URGuruDbContext db)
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
        var targetCount = Math.Clamp(ctx.Options.PayoutCount, 0, 25);
        if (targetCount == 0)
        {
            return;
        }

        var existingPayouts = await db.TeacherPayouts
            .OrderBy(p => p.CreatedAtUtc)
            .ThenBy(p => p.Id)
            .ToListAsync(ct);

        foreach (var existingPayout in existingPayouts.Take(targetCount))
        {
            ctx.Track("TeacherPayouts", existingPayout.Id, false);
        }

        if (existingPayouts.Count >= targetCount)
        {
            return;
        }

        var eligibleEarnings = await db.TeacherEarnings
            .Where(e => e.Status == TeacherEarningStatus.EligibleForPayout)
            .OrderBy(e => e.CalculatedAtUtc)
            .ToListAsync(ct);

        var earningsByTeacher = eligibleEarnings
            .GroupBy(e => e.TeacherProfileId)
            .Where(g => g.Sum(x => x.NetAmount) > 0)
            .OrderBy(g => g.Key)
            .ToList();

        if (earningsByTeacher.Count == 0)
        {
            return;
        }

        var createdPayouts = existingPayouts.Count;
        var statuses = new[]
        {
            TeacherPayoutStatus.Processed,
            TeacherPayoutStatus.Processed,
            TeacherPayoutStatus.Approved,
            TeacherPayoutStatus.Draft,
            TeacherPayoutStatus.Cancelled
        };

        for (var round = 0; round < 3 && createdPayouts < targetCount; round++)
        {
            foreach (var group in earningsByTeacher)
            {
                if (createdPayouts >= targetCount) break;

                var payoutNumber = createdPayouts + 1;
                var payoutId = DemoSeedConstants.GuidFor($"teacher-payout:{group.Key:N}:{round + 1}");
                var existing = await db.TeacherPayouts.FirstOrDefaultAsync(p => p.Id == payoutId, ct);
                if (existing is not null)
                {
                    ctx.Track("TeacherPayouts", existing.Id, false);
                    createdPayouts++;
                    continue;
                }

                var available = group
                    .Where(e => e.Status == TeacherEarningStatus.EligibleForPayout)
                    .ToList();

                if (available.Count == 0) continue;

                var payoutSlice = available.Take(Math.Max(1, available.Count / 2)).ToList();
                var amount = payoutSlice.Sum(e => e.NetAmount);
                if (amount <= 0) continue;

                var status = statuses[createdPayouts % statuses.Length];
                var createdAt = now.AddDays(-(14 - createdPayouts));

                var payout = new TeacherPayout
                {
                    Id = payoutId,
                    TeacherProfileId = group.Key,
                    Amount = amount,
                    CurrencyCode = "LKR",
                    Status = status,
                    ApprovedByAdminId = status is TeacherPayoutStatus.Approved or TeacherPayoutStatus.Processed ? primaryAdminId : null,
                    ProcessedByAdminId = status == TeacherPayoutStatus.Processed ? primaryAdminId : null,
                    BankReference = status == TeacherPayoutStatus.Processed ? $"BOC-DEMO-{payoutNumber:D5}" : null,
                    IdempotencyKey = $"demo-payout-{payoutId:N}",
                    Reason = status switch
                    {
                        TeacherPayoutStatus.Processed => "Monthly teacher earnings settlement completed.",
                        TeacherPayoutStatus.Approved => "Approved by Finance Admin; queued for bank disbursement.",
                        TeacherPayoutStatus.Cancelled => "Cancelled payout draft superseded by updated statement.",
                        _ => "Draft teacher payout statement under finance verification."
                    },
                    ProcessedAtUtc = status == TeacherPayoutStatus.Processed ? createdAt.AddHours(12) : null,
                    CreatedAtUtc = createdAt
                };

                if (status == TeacherPayoutStatus.Processed)
                {
                    foreach (var earning in payoutSlice)
                    {
                        earning.Status = TeacherEarningStatus.PaidOut;
                    }
                }

                db.TeacherPayouts.Add(payout);
                ctx.Track("TeacherPayouts", payout.Id, true);
                createdPayouts++;
            }
        }

        await db.SaveChangesAsync(ct);
    }
}
