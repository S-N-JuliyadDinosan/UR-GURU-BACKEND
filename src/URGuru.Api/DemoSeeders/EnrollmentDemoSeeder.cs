using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Commerce.Domain;

namespace URGuru.Api.DemoSeeders;

public sealed class EnrollmentDemoSeeder(URGuruDbContext db)
{
    public async Task SeedAsync(DemoSeedContext ctx)
    {
        var ct = ctx.CancellationToken;
        var now = ctx.ReferenceNowUtc;
        var targetCount = Math.Clamp(ctx.Options.EnrollmentCount, 1, 300);

        var batchesById = ctx.Batches.ToDictionary(b => b.Id);
        var existingPairs = (await db.Enrollments
            .Select(e => new { e.Id, e.StudentId, e.BatchId })
            .ToListAsync(ct))
            .ToDictionary(x => (x.StudentId, x.BatchId), x => x.Id);

        var occupiedByBatch = await db.Enrollments
            .Where(e => e.Status == EnrollmentStatus.Active)
            .GroupBy(e => e.BatchId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        // 1. Create enrollments strictly corresponding to Paid / Pending / Cancelled orders
        foreach (var order in ctx.Orders)
        {
            if (ctx.Enrollments.Count >= targetCount)
            {
                break;
            }

            if (!batchesById.TryGetValue(order.BatchId, out var batch))
            {
                continue;
            }

            if (existingPairs.TryGetValue((order.StudentId, order.BatchId), out var existingId))
            {
                var existingEnrollment = await db.Enrollments.FirstAsync(e => e.Id == existingId, ct);
                ctx.Enrollments.Add(existingEnrollment);
                ctx.Track("Enrollments", existingEnrollment.Id, false);
                continue;
            }

            var status = order.Status switch
            {
                OrderStatus.Paid when batch.Status == BatchStatus.Completed => EnrollmentStatus.Completed,
                OrderStatus.Paid => EnrollmentStatus.Active,
                OrderStatus.Pending => EnrollmentStatus.Pending,
                OrderStatus.Refunded => EnrollmentStatus.Refunded,
                _ => EnrollmentStatus.Cancelled
            };

            if (status == EnrollmentStatus.Active)
            {
                var occupied = occupiedByBatch.GetValueOrDefault(batch.Id);
                if (occupied >= batch.Capacity)
                {
                    continue;
                }
                occupiedByBatch[batch.Id] = occupied + 1;
            }

            var accessStarts = order.PaidAtUtc ?? order.CreatedAtUtc;
            var accessEnds = status == EnrollmentStatus.Completed
                ? now.AddDays(-5)
                : new DateTimeOffset(batch.EndsOn.ToDateTime(TimeOnly.MaxValue), TimeSpan.Zero);

            var enrollment = new Enrollment
            {
                Id = DemoSeedConstants.GuidFor($"enrollment:{order.StudentId:N}:{order.BatchId:N}"),
                StudentId = order.StudentId,
                BatchId = order.BatchId,
                OrderId = order.Id,
                Status = status,
                AccessStartsAtUtc = accessStarts,
                AccessEndsAtUtc = accessEnds,
                EnrolledAtUtc = order.CreatedAtUtc,
                UpdatedAtUtc = order.PaidAtUtc ?? order.CreatedAtUtc
            };

            db.Enrollments.Add(enrollment);
            ctx.Enrollments.Add(enrollment);
            existingPairs[(enrollment.StudentId, enrollment.BatchId)] = enrollment.Id;
            ctx.Track("Enrollments", enrollment.Id, true);
        }

        // 2. Top up remaining target enrollment count with direct complimentary / admin-granted enrollments if needed
        var eligibleStudents = ctx.Students
            .Where(s => !string.Equals(s.User.Email, DemoSeedConstants.StudentNewEmail, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var activeBatches = ctx.Batches
            .Where(b => b.Status is BatchStatus.Ongoing or BatchStatus.Scheduled or BatchStatus.Completed)
            .ToList();

        if (eligibleStudents.Count > 0 && activeBatches.Count > 0)
        {
            for (var round = 0; round < 5 && ctx.Enrollments.Count < targetCount; round++)
            {
                foreach (var student in eligibleStudents)
                {
                    if (ctx.Enrollments.Count >= targetCount) break;
                    var batchIndex = ((student.Profile.Id.GetHashCode() & 0x7FFFFFFF) + round) % activeBatches.Count;
                    var batch = activeBatches[batchIndex];
                    if (existingPairs.TryGetValue((student.Profile.Id, batch.Id), out var existingCompId))
                    {
                        if (!ctx.Enrollments.Any(e => e.Id == existingCompId))
                        {
                            var existingComp = await db.Enrollments.FirstAsync(e => e.Id == existingCompId, ct);
                            ctx.Enrollments.Add(existingComp);
                            ctx.Track("Enrollments", existingComp.Id, false);
                        }
                        continue;
                    }

                    var status = batch.Status == BatchStatus.Completed ? EnrollmentStatus.Completed : EnrollmentStatus.Active;
                    if (status == EnrollmentStatus.Active)
                    {
                        var occupied = occupiedByBatch.GetValueOrDefault(batch.Id);
                        if (occupied >= batch.Capacity) continue;
                        occupiedByBatch[batch.Id] = occupied + 1;
                    }

                    var enrollment = new Enrollment
                    {
                        Id = DemoSeedConstants.GuidFor($"enrollment:{student.Profile.Id:N}:{batch.Id:N}"),
                        StudentId = student.Profile.Id,
                        BatchId = batch.Id,
                        OrderId = null,
                        Status = status,
                        AccessStartsAtUtc = now.AddDays(-20),
                        AccessEndsAtUtc = status == EnrollmentStatus.Completed ? now.AddDays(-3) : now.AddDays(45),
                        EnrolledAtUtc = now.AddDays(-20),
                        UpdatedAtUtc = now.AddDays(-20)
                    };

                    db.Enrollments.Add(enrollment);
                    ctx.Enrollments.Add(enrollment);
                    existingPairs[(enrollment.StudentId, enrollment.BatchId)] = enrollment.Id;
                    ctx.Track("Enrollments", enrollment.Id, true);
                }
            }
        }

        await db.SaveChangesAsync(ct);
    }
}
