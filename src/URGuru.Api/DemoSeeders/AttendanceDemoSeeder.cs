using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.LiveSessions.Domain;

namespace URGuru.Api.DemoSeeders;

public sealed class AttendanceDemoSeeder(URGuruDbContext db)
{
    public async Task SeedAsync(DemoSeedContext ctx)
    {
        var ct = ctx.CancellationToken;
        var targetCount = Math.Clamp(ctx.Options.AttendanceCount, 0, 500);
        if (targetCount == 0)
        {
            return;
        }

        var attendedSessions = ctx.LiveSessions
            .Where(s => s.Status is LiveSessionStatus.Completed or LiveSessionStatus.Active)
            .OrderBy(s => s.ScheduledStartAtUtc)
            .ToList();

        if (attendedSessions.Count == 0)
        {
            return;
        }

        var activeEnrollmentsByBatch = ctx.Enrollments
            .Where(e => e.Status is EnrollmentStatus.Active or EnrollmentStatus.Completed)
            .GroupBy(e => e.BatchId)
            .ToDictionary(g => g.Key, g => g.Select(e => e.StudentId).Distinct().ToList());

        var existingKeys = (await db.LiveAttendances
            .Select(a => new { a.LiveSessionId, a.StudentId })
            .ToListAsync(ct))
            .Select(x => (x.LiveSessionId, x.StudentId))
            .ToHashSet();

        var createdOrTracked = 0;

        for (var sIdx = 0; sIdx < attendedSessions.Count && createdOrTracked < targetCount; sIdx++)
        {
            var session = attendedSessions[sIdx];
            if (!activeEnrollmentsByBatch.TryGetValue(session.BatchId, out var enrolledStudents))
            {
                continue;
            }

            for (var eIdx = 0; eIdx < enrolledStudents.Count && createdOrTracked < targetCount; eIdx++)
            {
                // Leave ~15% absent to create realistic attendance analytics & absent scenarios
                if ((sIdx + eIdx) % 7 == 6)
                {
                    continue;
                }

                var studentId = enrolledStudents[eIdx];
                if (existingKeys.Contains((session.Id, studentId)))
                {
                    createdOrTracked++;
                    continue;
                }

                var attendanceId = DemoSeedConstants.GuidFor($"live-attendance:{session.Id:N}:{studentId:N}");
                var joinedAt = (session.ActualStartAtUtc ?? session.ScheduledStartAtUtc).AddMinutes(eIdx % 8);
                DateTimeOffset? leftAt = session.Status == LiveSessionStatus.Completed
                    ? (session.ActualEndAtUtc ?? session.ScheduledEndAtUtc).AddMinutes(-(eIdx % 5))
                    : null;

                var duration = leftAt.HasValue
                    ? Math.Max(300, (int)(leftAt.Value - joinedAt).TotalSeconds)
                    : (int?)null;

                var attendance = new LiveAttendance
                {
                    Id = attendanceId,
                    LiveSessionId = session.Id,
                    StudentId = studentId,
                    JoinedAtUtc = joinedAt,
                    LeftAtUtc = leftAt,
                    DurationSeconds = duration,
                    IsReconciled = session.Status == LiveSessionStatus.Completed,
                    ClosedReason = session.Status == LiveSessionStatus.Completed ? "SessionEnded" : null,
                    ProviderParticipantId = $"demo-part-{studentId:N}"[..24]
                };

                db.LiveAttendances.Add(attendance);
                existingKeys.Add((session.Id, studentId));
                ctx.Track("LiveAttendances", attendance.Id, true);
                createdOrTracked++;
            }
        }

        await db.SaveChangesAsync(ct);
    }
}
