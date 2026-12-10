using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.Modules.Classes.Domain;

namespace URGuru.Api.DemoSeeders;

public sealed class BatchDemoSeeder(URGuruDbContext db)
{
    private static readonly (DayOfWeek Day, TimeOnly Start, TimeOnly End)[] ScheduleSlots =
    [
        (DayOfWeek.Monday, new TimeOnly(17, 0), new TimeOnly(19, 0)),
        (DayOfWeek.Tuesday, new TimeOnly(17, 30), new TimeOnly(19, 30)),
        (DayOfWeek.Wednesday, new TimeOnly(16, 30), new TimeOnly(18, 30)),
        (DayOfWeek.Thursday, new TimeOnly(18, 0), new TimeOnly(20, 0)),
        (DayOfWeek.Friday, new TimeOnly(17, 0), new TimeOnly(19, 0)),
        (DayOfWeek.Saturday, new TimeOnly(8, 30), new TimeOnly(10, 30)),
        (DayOfWeek.Sunday, new TimeOnly(9, 0), new TimeOnly(11, 0))
    ];

    public async Task SeedAsync(DemoSeedContext ctx)
    {
        var ct = ctx.CancellationToken;
        var now = ctx.ReferenceNowUtc;
        var today = DateOnly.FromDateTime(now.UtcDateTime);

        var publishedOfferings = ctx.Offerings.Where(o => o.Status == ClassStatus.Published).ToList();
        var nonPublishedOfferings = ctx.Offerings.Where(o => o.Status != ClassStatus.Published).ToList();

        if (publishedOfferings.Count == 0 && nonPublishedOfferings.Count == 0)
        {
            ctx.Warnings.Add("No ClassOfferings found; skipping ClassBatches seeding.");
            return;
        }

        var targetBatchCount = Math.Clamp(ctx.Options.BatchCount, 1, 60);

        for (var i = 1; i <= targetBatchCount; i++)
        {
            ClassOffering offering;
            BatchStatus status;
            DateOnly startsOn;
            DateOnly endsOn;
            int capacity;

            if (i <= 20)
            {
                offering = publishedOfferings[(i - 1) % publishedOfferings.Count];
                status = BatchStatus.Ongoing;
                startsOn = today.AddDays(-35);
                endsOn = today.AddDays(55 + (i % 4) * 10);
                capacity = i % 5 == 0 ? 15 : 20;
            }
            else if (i <= 25)
            {
                offering = publishedOfferings[(i - 1) % publishedOfferings.Count];
                status = BatchStatus.Scheduled;
                startsOn = today.AddDays(7 + (i - 21) * 3);
                endsOn = startsOn.AddDays(75);
                capacity = 20;
            }
            else if (i <= 28)
            {
                offering = nonPublishedOfferings.FirstOrDefault(o => o.Status == ClassStatus.Archived)
                           ?? publishedOfferings[(i - 1) % publishedOfferings.Count];
                status = BatchStatus.Completed;
                startsOn = today.AddDays(-110);
                endsOn = today.AddDays(-15);
                capacity = 18;
            }
            else if (i == 29)
            {
                offering = publishedOfferings[0];
                status = BatchStatus.Cancelled;
                startsOn = today.AddDays(-10);
                endsOn = today.AddDays(40);
                capacity = 15;
            }
            else
            {
                offering = nonPublishedOfferings.FirstOrDefault(o => o.Status == ClassStatus.Draft)
                           ?? publishedOfferings[0];
                status = BatchStatus.Draft;
                startsOn = today.AddDays(14);
                endsOn = today.AddDays(90);
                capacity = 20;
            }

            var cohortNo = ((i - 1) / Math.Max(1, publishedOfferings.Count)) + 1;
            var batchId = DemoSeedConstants.GuidFor($"class-batch:{i:D2}:{offering.Id:N}");
            var batch = await db.ClassBatches
                .Include(b => b.BatchSchedules)
                .FirstOrDefaultAsync(b => b.Id == batchId, ct);

            var created = false;
            if (batch is null)
            {
                batch = new ClassBatch
                {
                    Id = batchId,
                    ClassOfferingId = offering.Id,
                    BatchName = $"2026 Cohort {cohortNo} - B{i:D2}",
                    Capacity = capacity,
                    Status = status,
                    StartsOn = startsOn,
                    EndsOn = endsOn,
                    CreatedAtUtc = now.AddDays(-45 + (i % 15)),
                    UpdatedAtUtc = now.AddDays(-1)
                };

                var slot1 = ScheduleSlots[(i - 1) % ScheduleSlots.Length];
                batch.BatchSchedules.Add(new BatchSchedule
                {
                    Id = DemoSeedConstants.GuidFor($"batch-schedule:{batchId:N}:1"),
                    BatchId = batchId,
                    DayOfWeek = slot1.Day,
                    StartTime = slot1.Start,
                    EndTime = slot1.End,
                    TimeZoneId = "Asia/Colombo",
                    EffectiveFrom = startsOn,
                    EffectiveTo = endsOn
                });

                // Add a second weekly slot on ~half of ongoing/scheduled batches (4 total billable hours/period)
                if (i % 2 == 1)
                {
                    var slot2 = ScheduleSlots[(i + 2) % ScheduleSlots.Length];
                    batch.BatchSchedules.Add(new BatchSchedule
                    {
                        Id = DemoSeedConstants.GuidFor($"batch-schedule:{batchId:N}:2"),
                        BatchId = batchId,
                        DayOfWeek = slot2.Day,
                        StartTime = slot2.Start,
                        EndTime = slot2.End,
                        TimeZoneId = "Asia/Colombo",
                        EffectiveFrom = startsOn,
                        EffectiveTo = endsOn
                    });
                }

                db.ClassBatches.Add(batch);
                created = true;
            }

            ctx.Batches.Add(batch);
            ctx.Track("ClassBatches", batch.Id, created);
        }

        await db.SaveChangesAsync(ct);
    }
}
