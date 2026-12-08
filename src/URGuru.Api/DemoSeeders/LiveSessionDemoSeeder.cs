using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.LiveSessions.Domain;

namespace URGuru.Api.DemoSeeders;

public sealed class LiveSessionDemoSeeder(URGuruDbContext db)
{
    public async Task SeedAsync(DemoSeedContext ctx)
    {
        var ct = ctx.CancellationToken;
        var now = ctx.ReferenceNowUtc;
        var targetCount = Math.Clamp(ctx.Options.LiveSessionCount, 1, 150);

        var sessionBatches = ctx.Batches
            .Where(b => b.Status is BatchStatus.Ongoing or BatchStatus.Scheduled or BatchStatus.Completed)
            .ToList();

        if (sessionBatches.Count == 0)
        {
            ctx.Warnings.Add("No active/completed batches available; skipping LiveSessions seeding.");
            return;
        }

        var offeringsById = ctx.Offerings.ToDictionary(o => o.Id);
        var teachersByProfileId = ctx.Teachers.ToDictionary(t => t.Profile.Id, t => t.User.Id);

        for (var i = 1; i <= targetCount; i++)
        {
            var batch = sessionBatches[(i - 1) % sessionBatches.Count];
            offeringsById.TryGetValue(batch.ClassOfferingId, out var offering);

            LiveSessionStatus status;
            DateTimeOffset schedStart;
            DateTimeOffset schedEnd;
            DateTimeOffset? actualStart = null;
            DateTimeOffset? actualEnd = null;
            DateTimeOffset? cancelledAt = null;
            string? cancelReason = null;

            if (i <= 25)
            {
                // Completed historical sessions
                status = LiveSessionStatus.Completed;
                schedStart = now.AddDays(-(31 - i)).Date.AddHours(11).AddMinutes(30); // 17:00 IST
                schedEnd = schedStart.AddHours(2);
                actualStart = schedStart.AddMinutes(2);
                actualEnd = schedEnd.AddMinutes(4);
            }
            else if (i <= 27)
            {
                // Today live / active right now (2 sessions)
                status = LiveSessionStatus.Active;
                schedStart = now.AddMinutes(-20);
                schedEnd = now.AddMinutes(100);
                actualStart = now.AddMinutes(-18);
            }
            else if (i <= 33)
            {
                // Scheduled for later today
                status = LiveSessionStatus.Scheduled;
                schedStart = now.AddHours(2 + (i - 28));
                schedEnd = schedStart.AddHours(2);
            }
            else if (i <= 45)
            {
                // Upcoming future sessions
                status = LiveSessionStatus.Scheduled;
                schedStart = now.AddDays(i - 32).Date.AddHours(12);
                schedEnd = schedStart.AddHours(2);
            }
            else
            {
                // Cancelled sessions
                status = LiveSessionStatus.Cancelled;
                schedStart = now.AddDays(i - 43).Date.AddHours(12);
                schedEnd = schedStart.AddHours(2);
                cancelledAt = now.AddDays(-1);
                cancelReason = "Rescheduled to avoid GCE A/L school term test conflict.";
            }

            var sessionId = DemoSeedConstants.GuidFor($"live-session:{i:D3}:{batch.Id:N}");
            var existing = await db.LiveSessions.FirstOrDefaultAsync(s => s.Id == sessionId, ct);
            if (existing is not null)
            {
                ctx.LiveSessions.Add(existing);
                ctx.Track("LiveSessions", existing.Id, false);
                continue;
            }

            var topicLabel = offering?.Title.Split('-')[0].Trim() ?? "A/L Live Lecture";
            var session = new LiveSession
            {
                Id = sessionId,
                BatchId = batch.Id,
                Title = $"{topicLabel} - Session {i:D2}",
                Description = $"Interactive A/L live session for {batch.BatchName}. LiveKit tokens are generated on demand during join.",
                ScheduledStartAtUtc = schedStart,
                ScheduledEndAtUtc = schedEnd,
                ProviderName = "LiveKit",
                ProviderSessionId = status is LiveSessionStatus.Completed or LiveSessionStatus.Active
                    ? $"demo-room-{sessionId:N}"
                    : null,
                Status = status,
                ActualStartAtUtc = actualStart,
                ActualEndAtUtc = actualEnd,
                CancelledAtUtc = cancelledAt,
                CancellationReason = cancelReason,
                CreatedAtUtc = schedStart.AddDays(-7),
                UpdatedAtUtc = now.AddHours(-1)
            };

            db.LiveSessions.Add(session);
            ctx.LiveSessions.Add(session);
            ctx.Track("LiveSessions", session.Id, true);

            // Record change logs for rescheduled or cancelled sessions
            if (offering is not null && teachersByProfileId.TryGetValue(offering.TeacherProfileId, out var teacherUserId))
            {
                if (status == LiveSessionStatus.Cancelled)
                {
                    var log = new LiveSessionChangeLog
                    {
                        Id = DemoSeedConstants.GuidFor($"live-change-cancel:{sessionId:N}"),
                        LiveSessionId = sessionId,
                        ActorUserId = teacherUserId,
                        ChangeType = "Cancelled",
                        Reason = cancelReason,
                        PreviousStartAtUtc = schedStart,
                        PreviousEndAtUtc = schedEnd,
                        CreatedAtUtc = cancelledAt ?? now.AddDays(-1)
                    };
                    db.LiveSessionChangeLogs.Add(log);
                    ctx.Track("LiveSessionChangeLogs", log.Id, true);
                }
                else if (i is 34 or 35 or 36)
                {
                    var log = new LiveSessionChangeLog
                    {
                        Id = DemoSeedConstants.GuidFor($"live-change-resched:{sessionId:N}"),
                        LiveSessionId = sessionId,
                        ActorUserId = teacherUserId,
                        ChangeType = "Rescheduled",
                        Reason = "Adjusted start window by 30 minutes to accommodate evening transport.",
                        PreviousStartAtUtc = schedStart.AddMinutes(-30),
                        PreviousEndAtUtc = schedEnd.AddMinutes(-30),
                        NewStartAtUtc = schedStart,
                        NewEndAtUtc = schedEnd,
                        CreatedAtUtc = now.AddDays(-2)
                    };
                    db.LiveSessionChangeLogs.Add(log);
                    ctx.Track("LiveSessionChangeLogs", log.Id, true);
                }
            }
        }

        await db.SaveChangesAsync(ct);
    }
}
