using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.Modules.LiveSessions.Domain;
using URGuru.Modules.Notifications.Domain;

namespace URGuru.Api.DemoSeeders;

public sealed class NotificationDemoSeeder(URGuruDbContext db)
{
    public async Task SeedAsync(DemoSeedContext ctx)
    {
        if (!ctx.Options.EnableNotifications)
        {
            return;
        }

        var ct = ctx.CancellationToken;
        var now = ctx.ReferenceNowUtc;
        var targetCount = Math.Clamp(ctx.Options.NotificationCount, 0, 400);
        if (targetCount == 0)
        {
            return;
        }

        var existingIds = (await db.Notifications.Select(n => n.Id).ToListAsync(ct)).ToHashSet();
        var userByStudentProfile = ctx.Students.ToDictionary(s => s.Profile.Id, s => s.User.Id);
        var userByTeacherProfile = ctx.Teachers.ToDictionary(t => t.Profile.Id, t => t.User.Id);
        var adminIds = ctx.Admins.Select(a => a.Id).ToList();

        var specs = new List<(Guid Id, Guid UserId, string Type, string Title, string Message, string? RelType, Guid? RelId, bool IsRead, DateTimeOffset CreatedAt)>();

        // 1. Student notifications from enrollments, payments, refunds, live sessions, assignments (deterministic ordering)
        foreach (var e in ctx.Enrollments.OrderBy(x => x.EnrolledAtUtc).ThenBy(x => x.Id).Take(40))
        {
            if (!userByStudentProfile.TryGetValue(e.StudentId, out var userId)) continue;
            specs.Add((
                DemoSeedConstants.GuidFor($"notif:enroll:{e.Id:N}"),
                userId,
                "EnrollmentConfirmed",
                "Class Enrollment Active",
                "Your A/L class batch enrollment is active. Check your schedule and study materials.",
                "Enrollment",
                e.Id,
                specs.Count % 2 == 0,
                e.EnrolledAtUtc.AddMinutes(5)));
        }

        foreach (var p in ctx.Payments.OrderBy(x => x.CreatedAtUtc).ThenBy(x => x.Id).Take(25))
        {
            var order = ctx.Orders.FirstOrDefault(o => o.Id == p.OrderId);
            if (order is null || !userByStudentProfile.TryGetValue(order.StudentId, out var userId)) continue;
            var isFailed = p.Status is Modules.Commerce.Domain.PaymentStatus.Failed or Modules.Commerce.Domain.PaymentStatus.Cancelled;
            specs.Add((
                DemoSeedConstants.GuidFor($"notif:pay:{p.Id:N}"),
                userId,
                isFailed ? "PaymentFailed" : "PaymentConfirmed",
                isFailed ? "Payment Requires Attention" : "Payment Receipt Confirmed",
                isFailed
                    ? $"Payment {p.ProviderTransactionId} ({p.Amount:0.00} LKR) did not complete."
                    : $"Received {p.Amount:0.00} LKR for {order.ClassTitleSnapshot}.",
                "Payment",
                p.Id,
                !isFailed && specs.Count % 3 == 0,
                p.CreatedAtUtc.AddMinutes(4)));
        }

        foreach (var session in ctx.LiveSessions.OrderBy(x => x.ScheduledStartAtUtc).ThenBy(x => x.Id).Take(35))
        {
            var enrolled = ctx.Enrollments
                .Where(e => e.BatchId == session.BatchId)
                .OrderBy(e => e.StudentId)
                .Take(2)
                .ToList();
            foreach (var e in enrolled)
            {
                if (!userByStudentProfile.TryGetValue(e.StudentId, out var userId)) continue;
                var isCancelled = session.Status == LiveSessionStatus.Cancelled;
                specs.Add((
                    DemoSeedConstants.GuidFor($"notif:live:{session.Id:N}:{userId:N}"),
                    userId,
                    isCancelled ? "LiveSessionCancelled" : "LiveSessionReminder",
                    isCancelled ? "Live Class Cancelled" : "Upcoming Live Class Session",
                    isCancelled
                        ? $"{session.Title} was cancelled: {session.CancellationReason}"
                        : $"{session.Title} is scheduled at {session.ScheduledStartAtUtc:yyyy-MM-dd HH:mm} UTC.",
                    "LiveSession",
                    session.Id,
                    false,
                    now.AddHours(-(specs.Count % 24))));
            }
        }

        foreach (var a in ctx.Assignments.OrderBy(x => x.AssignedAtUtc).ThenBy(x => x.Id).Take(20))
        {
            foreach (var link in a.AssignmentStudents.OrderBy(x => x.StudentId).Take(2))
            {
                if (!userByStudentProfile.TryGetValue(link.StudentId, out var userId)) continue;
                specs.Add((
                    DemoSeedConstants.GuidFor($"notif:assign:{a.Id:N}:{userId:N}"),
                    userId,
                    link.CompletedAtUtc.HasValue ? "ExamResultReady" : "NewXactAssignment",
                    link.CompletedAtUtc.HasValue ? "XACT Assessment Scored" : "New XACT Practice Assignment",
                    link.CompletedAtUtc.HasValue
                        ? "Your XACT assessment score and topic breakdown are now available."
                        : $"Complete your teacher-assigned XACT paper before {a.DueAtUtc:yyyy-MM-dd}.",
                    "XactAssignment",
                    a.Id,
                    link.CompletedAtUtc.HasValue,
                    a.AssignedAtUtc.AddMinutes(10)));
            }
        }

        // 2. Teacher & Admin notifications
        foreach (var t in ctx.Teachers)
        {
            specs.Add((
                DemoSeedConstants.GuidFor($"notif:teacher-verif:{t.Profile.Id:N}"),
                t.User.Id,
                "TeacherVerificationUpdate",
                $"Teacher Application: {t.Profile.ApplicationStage}",
                t.Profile.VerificationStatus == Modules.Profiles.Domain.VerificationStatus.Approved
                    ? "Your teacher application is approved and published on UR-GURU."
                    : $"Current application status: {t.Profile.ApplicationStage}.",
                "TeacherProfile",
                t.Profile.Id,
                t.Profile.VerificationStatus == Modules.Profiles.Domain.VerificationStatus.Approved,
                now.AddDays(-5)));
        }

        foreach (var adminId in adminIds)
        {
            foreach (var r in ctx.Refunds)
            {
                specs.Add((
                    DemoSeedConstants.GuidFor($"notif:admin-refund:{r.Id:N}:{adminId:N}"),
                    adminId,
                    "RefundReviewRequired",
                    $"Refund {r.Status}: {r.Amount:0.00} LKR",
                    $"Refund request ({r.Reason}) requires Finance Admin attention/tracking.",
                    "Refund",
                    r.Id,
                    r.Status == Modules.Commerce.Domain.RefundStatus.Processed,
                    r.CreatedAtUtc.AddMinutes(15)));
            }
        }

        // Pad up to targetCount across students if needed with realistic reminders
        var idx = 0;
        while (specs.Count < targetCount && ctx.Students.Count > 0)
        {
            idx++;
            var student = ctx.Students[idx % ctx.Students.Count];
            specs.Add((
                DemoSeedConstants.GuidFor($"notif:pad:{idx:D4}:{student.User.Id:N}"),
                student.User.Id,
                idx % 2 == 0 ? "XactStudyTip" : "ScheduleReminder",
                idx % 2 == 0 ? "XACT Weekly Revision Streak" : "Weekly A/L Timetable Ready",
                idx % 2 == 0
                    ? "Try a 10-question timed XACT mock quiz in your stream subjects this week."
                    : "Review your upcoming live batch schedule and download unit notes.",
                null,
                null,
                idx % 3 != 0,
                now.AddHours(-idx)));
        }

        foreach (var s in specs.Take(targetCount))
        {
            if (existingIds.Contains(s.Id))
            {
                ctx.Track("Notifications", s.Id, false);
                continue;
            }

            db.Notifications.Add(new Notification
            {
                Id = s.Id,
                UserId = s.UserId,
                Type = s.Type,
                Title = s.Title,
                Message = s.Message,
                RelatedEntityType = s.RelType,
                RelatedEntityId = s.RelId,
                IsRead = s.IsRead,
                ReadAtUtc = s.IsRead ? s.CreatedAt.AddHours(2) : null,
                CreatedAtUtc = s.CreatedAt
            });
            existingIds.Add(s.Id);
            ctx.Track("Notifications", s.Id, true);
        }

        await db.SaveChangesAsync(ct);
    }
}
