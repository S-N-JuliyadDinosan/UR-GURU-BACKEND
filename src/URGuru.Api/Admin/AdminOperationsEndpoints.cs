using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Classes;
using URGuru.Api.Common;
using URGuru.Api.LiveSessions;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Security;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Commerce.Domain;
using URGuru.Modules.Community.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.LiveSessions.Domain;
using URGuru.Modules.Safeguarding.Domain;

namespace URGuru.Api.Admin;

public sealed record AdminReasonRequest(string? Reason);
public sealed record AdminLiveSessionRow(Guid Id, string Title, Guid ClassId, string ClassCode, string ClassTitle, Guid BatchId,
    string BatchName, Guid TutorId, string TutorName, DateTimeOffset ScheduledStartAtUtc, DateTimeOffset ScheduledEndAtUtc,
    string Status, DateTimeOffset? ActualStartAtUtc, DateTimeOffset? ActualEndAtUtc, int Attendees, int EnrolledStudents,
    int TrialBookings, DateTimeOffset? FlaggedAtUtc, string? FlagReason, string? CancellationReason);
public sealed record AdminLiveSessionStats(int Total, int Upcoming, int Today, int Live, int Completed, int Cancelled,
    int Flagged, int CompletedLast7Days);
public sealed record AdminEnrollmentRow(Guid Id, Guid StudentId, string StudentCode, string StudentName, Guid ClassId,
    string ClassCode, string ClassTitle, Guid BatchId, string BatchName, string BatchStatus, string Status,
    DateTimeOffset EnrolledAtUtc, DateTimeOffset AccessStartsAtUtc, DateTimeOffset? AccessEndsAtUtc, Guid? OrderId,
    decimal? AmountPaid, DateTimeOffset? OnHoldAtUtc, string? HoldReason);
public sealed record AdminEnrollmentStats(int Total, int Active, int OnHold, int Pending, int Ended);
public sealed record RefundInformationRequest(string? Message);
public sealed record RefundInformationReply(string? Response);
public sealed record EscalateReportRequest(string? Reason, bool Safeguarding);
public sealed record EscalateReportResponse(Guid SupportCaseId);

/// <summary>
/// Admin operations that were prototype-only: live class oversight, enrollment holds, payment flags/reconciliation,
/// refund information requests, content escalation, guardian suspension, course change requests and tutor closure.
/// </summary>
public static class AdminOperationsEndpoints
{
    private static readonly string[] SessionFilters = ["Upcoming", "Today", "Live", "Completed", "Cancelled", "Flagged"];
    private static readonly string[] EnrollmentFilters = ["Active", "OnHold", "Pending", "Completed", "Cancelled", "Refunded"];

    public static IEndpointRouteBuilder MapAdminOperationsEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/v1/admin").WithTags("Admin Operations").NoStore()
            .RequireAuthorization(AuthorizationPolicies.AdminOnly);

        admin.MapGet("/live-sessions", LiveSessions).Produces<PagedResult<AdminLiveSessionRow>>(200).ProducesProblem(400)
            .WithSummary("All live sessions (admin)").WithDescription("status: Upcoming|Today|Live|Completed|Cancelled|Flagged.");
        admin.MapGet("/live-sessions/stats", LiveSessionStats).Produces<AdminLiveSessionStats>(200);
        admin.MapPost("/live-sessions/{sessionId:guid}/cancel", CancelSession).Produces<AdminLiveSessionRow>(200)
            .ProducesProblem(400).ProducesProblem(404).ProducesProblem(409).WithSummary("Cancel a scheduled session (admin)");
        admin.MapPost("/live-sessions/{sessionId:guid}/flag", FlagSession).Produces<AdminLiveSessionRow>(200)
            .WithSummary("Flag a session for review");
        admin.MapPost("/live-sessions/{sessionId:guid}/clear-flag", ClearSessionFlag).Produces<AdminLiveSessionRow>(200)
            .WithSummary("Clear a session review flag");

        admin.MapGet("/enrollments", Enrollments).Produces<PagedResult<AdminEnrollmentRow>>(200).ProducesProblem(400)
            .WithSummary("All enrollments (admin)").WithDescription("status: Active|OnHold|Pending|Completed|Cancelled|Refunded.");
        admin.MapGet("/enrollments/stats", EnrollmentStats).Produces<AdminEnrollmentStats>(200);
        admin.MapPost("/enrollments/{enrollmentId:guid}/hold", HoldEnrollment).Produces<AdminEnrollmentRow>(200)
            .WithSummary("Put an enrollment on hold (pauses class and material access)");
        admin.MapPost("/enrollments/{enrollmentId:guid}/release", ReleaseEnrollment).Produces<AdminEnrollmentRow>(200)
            .WithSummary("Release an enrollment hold");

        admin.MapPost("/payments/{paymentId:guid}/flag", FlagPayment).WithSummary("Flag a payment for finance review");
        admin.MapPost("/payments/{paymentId:guid}/clear-flag", ClearPaymentFlag).WithSummary("Clear a payment flag");
        admin.MapPost("/payments/{paymentId:guid}/reconcile", ReconcilePayment)
            .WithSummary("Mark a settled payment as reconciled against the gateway statement");

        admin.MapPost("/refunds/{refundId:guid}/request-information", RequestRefundInformation)
            .WithSummary("Ask the student for more information before deciding a refund");
        app.MapGroup("/api/v1/refunds").WithTags("Payments").NoStore().MapPost("/{refundId:guid}/information", ReplyRefundInformation)
            .RequireAuthorization(AuthorizationPolicies.StudentOnly).WithSummary("Student reply to a refund information request");

        admin.MapPost("/community/reports/{reportId:guid}/escalate", EscalateReport).Produces<EscalateReportResponse>(201)
            .ProducesProblem(404).ProducesProblem(409).WithSummary("Escalate a content report to a support/safeguarding case");

        admin.MapPost("/guardians/{guardianId:guid}/suspend", SuspendGuardian).WithSummary("Suspend a guardian contact");
        admin.MapPost("/guardians/{guardianId:guid}/reactivate", ReactivateGuardian).WithSummary("Reactivate a guardian contact");

        admin.MapPost("/classes/{classId:guid}/request-changes", RequestClassChanges)
            .WithSummary("Send course review feedback to the tutor (cleared when published)");

        admin.MapPost("/tutors/{tutorId:guid}/close", CloseTutor).ProducesProblem(409)
            .WithSummary("Permanently close a tutor account").WithDescription(
                "Blocked while the tutor has scheduled/ongoing batches with enrolled students. Archives classes, hides the profile, signs the tutor out.");
        return app;
    }

    internal static string? Reason(string? value, int min = 10, int max = 500) =>
        ApiCommon.Clean(value) is { } r && r.Length >= min && r.Length <= max ? r : null;

    private static IResult ReasonProblem(int min = 10, int max = 500) =>
        ApiCommon.Problem(400, "Reason required", $"A reason of {min}–{max} characters is required.");

    // ------------------------------------------------------------------------------------------ live sessions

    private sealed class SessionRow
    {
        public LiveSession Session { get; init; } = null!;
        public ClassBatch Batch { get; init; } = null!;
        public ClassOffering Class { get; init; } = null!;
        public Guid TutorId { get; init; }
        public string TutorName { get; init; } = "";
    }

    private static IQueryable<SessionRow> SessionQuery(URGuruDbContext db) =>
        from s in db.LiveSessions.AsNoTracking()
        join b in db.ClassBatches.AsNoTracking() on s.BatchId equals b.Id
        join c in db.ClassOfferings.AsNoTracking() on b.ClassOfferingId equals c.Id
        join t in db.TeacherProfiles.AsNoTracking() on c.TeacherProfileId equals t.Id
        join u in db.Users.AsNoTracking() on t.UserId equals u.Id
        select new SessionRow { Session = s, Batch = b, Class = c, TutorId = t.Id, TutorName = u.FullName };

    private static async Task<List<AdminLiveSessionRow>> SessionRowsAsync(URGuruDbContext db, List<SessionRow> rows,
        DateTimeOffset now, CancellationToken ct)
    {
        var ids = rows.Select(r => r.Session.Id).ToList();
        var batchIds = rows.Select(r => r.Batch.Id).Distinct().ToList();
        var attendees = await db.LiveAttendances.AsNoTracking().Where(a => ids.Contains(a.LiveSessionId))
            .Select(a => new { a.LiveSessionId, a.StudentId }).Distinct().ToListAsync(ct);
        var enrolled = await db.EntitledEnrollments(now).Where(e => batchIds.Contains(e.BatchId))
            .GroupBy(e => e.BatchId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var trials = await db.TrialBookings.AsNoTracking()
            .Where(t => ids.Contains(t.LiveSessionId) && t.Status != TrialBookingStatus.Cancelled)
            .GroupBy(t => t.LiveSessionId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        return rows.Select(r => new AdminLiveSessionRow(r.Session.Id, r.Session.Title, r.Class.Id, r.Class.ClassCode,
            r.Class.Title, r.Batch.Id, r.Batch.BatchName, r.TutorId, r.TutorName, r.Session.ScheduledStartAtUtc,
            r.Session.ScheduledEndAtUtc, DisplayStatus(r.Session.Status), r.Session.ActualStartAtUtc, r.Session.ActualEndAtUtc,
            attendees.Count(a => a.LiveSessionId == r.Session.Id),
            enrolled.FirstOrDefault(e => e.Key == r.Batch.Id)?.Count ?? 0,
            trials.FirstOrDefault(t => t.Key == r.Session.Id)?.Count ?? 0,
            r.Session.FlaggedAtUtc, r.Session.FlagReason, r.Session.CancellationReason)).ToList();
    }

    private static string DisplayStatus(LiveSessionStatus status) => status == LiveSessionStatus.Active ? "Live" : status.ToString();

    private static async Task<IResult> LiveSessions(int? page, int? pageSize, string? search, string? status,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        if ((status is not null && status != "" && !SessionFilters.Contains(status)) || search?.Length > 100)
            return ApiCommon.Problem(400, "Invalid filter");
        var now = time.GetUtcNow();
        var dayStart = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
        var q = SessionQuery(db);
        if (ApiCommon.Clean(search) is { } s)
            q = q.Where(r => r.Session.Title.Contains(s) || r.Class.Title.Contains(s) || r.Class.ClassCode.Contains(s) ||
                r.Batch.BatchName.Contains(s) || r.TutorName.Contains(s));
        q = status switch
        {
            "Upcoming" => q.Where(r => r.Session.Status == LiveSessionStatus.Scheduled && r.Session.ScheduledStartAtUtc >= now),
            "Today" => q.Where(r => r.Session.ScheduledStartAtUtc >= dayStart && r.Session.ScheduledStartAtUtc < dayStart.AddDays(1)),
            "Live" => q.Where(r => r.Session.Status == LiveSessionStatus.Active),
            "Completed" => q.Where(r => r.Session.Status == LiveSessionStatus.Completed),
            "Cancelled" => q.Where(r => r.Session.Status == LiveSessionStatus.Cancelled),
            "Flagged" => q.Where(r => r.Session.FlaggedAtUtc != null),
            _ => q
        };
        q = status is "Upcoming" or "Today"
            ? q.OrderBy(r => r.Session.ScheduledStartAtUtc).ThenBy(r => r.Session.Id)
            : q.OrderByDescending(r => r.Session.ScheduledStartAtUtc).ThenBy(r => r.Session.Id);
        var total = await q.CountAsync(ct);
        var rows = await q.Skip((p - 1) * size).Take(size).ToListAsync(ct);
        return Results.Ok(new PagedResult<AdminLiveSessionRow>(await SessionRowsAsync(db, rows, now, ct), p, size, total,
            (int)Math.Ceiling(total / (double)size)));
    }

    private static async Task<IResult> LiveSessionStats(URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var dayStart = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
        var rows = await db.LiveSessions.AsNoTracking()
            .Select(s => new { s.Status, s.ScheduledStartAtUtc, s.ActualEndAtUtc, s.ScheduledEndAtUtc, Flagged = s.FlaggedAtUtc != null })
            .ToListAsync(ct);
        return Results.Ok(new AdminLiveSessionStats(rows.Count,
            rows.Count(r => r.Status == LiveSessionStatus.Scheduled && r.ScheduledStartAtUtc >= now),
            rows.Count(r => r.ScheduledStartAtUtc >= dayStart && r.ScheduledStartAtUtc < dayStart.AddDays(1)),
            rows.Count(r => r.Status == LiveSessionStatus.Active), rows.Count(r => r.Status == LiveSessionStatus.Completed),
            rows.Count(r => r.Status == LiveSessionStatus.Cancelled), rows.Count(r => r.Flagged),
            rows.Count(r => r.Status == LiveSessionStatus.Completed && (r.ActualEndAtUtc ?? r.ScheduledEndAtUtc) >= now.AddDays(-7))));
    }

    private static async Task<IResult> SessionResultAsync(URGuruDbContext db, Guid id, DateTimeOffset now, CancellationToken ct) =>
        Results.Ok((await SessionRowsAsync(db, await SessionQuery(db).Where(r => r.Session.Id == id).ToListAsync(ct), now, ct))[0]);

    private static async Task<IResult> CancelSession(Guid sessionId, AdminReasonRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (Reason(request.Reason) is not { } reason) return ReasonProblem();
        var session = await db.LiveSessions.SingleOrDefaultAsync(s => s.Id == sessionId, ct);
        if (session is null) return ApiCommon.NotFound("Session");
        if (session.Status != LiveSessionStatus.Scheduled)
            return ApiCommon.Problem(409, "Session not cancellable", $"Only scheduled sessions can be cancelled (this one is {DisplayStatus(session.Status)}).");
        var now = time.GetUtcNow();
        session.Status = LiveSessionStatus.Cancelled;
        session.CancelledAtUtc = now;
        session.CancellationReason = reason;
        session.UpdatedAtUtc = now;
        var message = $"The class scheduled at {session.ScheduledStartAtUtc:yyyy-MM-dd HH:mm} UTC was cancelled by UR GURU. Reason: {reason}";
        foreach (var studentUser in await LiveSessionEndpoints.EntitledStudentUserIdsAsync(db, session.BatchId, now, ct))
            db.Notify(studentUser, "LiveSessionCancelled", $"Live class cancelled: {session.Title}", message, "LiveSession", session.Id, now);
        var tutorUser = await (from b in db.ClassBatches
                               join c in db.ClassOfferings on b.ClassOfferingId equals c.Id
                               join t in db.TeacherProfiles on c.TeacherProfileId equals t.Id
                               where b.Id == session.BatchId
                               select t.UserId).SingleAsync(ct);
        db.Notify(tutorUser, "LiveSessionCancelled", $"Live class cancelled: {session.Title}", message, "LiveSession", session.Id, now);
        foreach (var trial in await db.TrialBookings.Where(t => t.LiveSessionId == session.Id &&
                     (t.Status == TrialBookingStatus.Booked || t.Status == TrialBookingStatus.Confirmed)).ToListAsync(ct))
        {
            trial.Status = TrialBookingStatus.Cancelled;
            trial.Note = "Live session cancelled.";
            trial.UpdatedAtUtc = now;
            if (await db.StudentProfiles.Where(sp => sp.Id == trial.StudentId).Select(sp => (Guid?)sp.UserId).SingleOrDefaultAsync(ct) is { } u)
                db.Notify(u, "TrialCancelled", "Free trial cancelled", message, "TrialBooking", trial.Id, now);
        }
        db.Audit(principal.UserId(), "LiveSessionCancelledByAdmin", "LiveSession", session.Id, reason, at: now);
        await db.SaveChangesAsync(ct);
        return await SessionResultAsync(db, session.Id, now, ct);
    }

    private static async Task<IResult> FlagSession(Guid sessionId, AdminReasonRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (Reason(request.Reason) is not { } reason) return ReasonProblem();
        var session = await db.LiveSessions.SingleOrDefaultAsync(s => s.Id == sessionId, ct);
        if (session is null) return ApiCommon.NotFound("Session");
        var now = time.GetUtcNow();
        session.FlaggedAtUtc = now;
        session.FlagReason = reason;
        db.Audit(principal.UserId(), "LiveSessionFlagged", "LiveSession", session.Id, reason, at: now);
        await db.SaveChangesAsync(ct);
        return await SessionResultAsync(db, session.Id, now, ct);
    }

    private static async Task<IResult> ClearSessionFlag(Guid sessionId, AdminReasonRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (Reason(request.Reason) is not { } reason) return ReasonProblem();
        var session = await db.LiveSessions.SingleOrDefaultAsync(s => s.Id == sessionId, ct);
        if (session is null) return ApiCommon.NotFound("Session");
        var now = time.GetUtcNow();
        if (session.FlaggedAtUtc is not null)
        {
            var before = new { session.FlaggedAtUtc, session.FlagReason };
            session.FlaggedAtUtc = null;
            session.FlagReason = null;
            db.Audit(principal.UserId(), "LiveSessionFlagCleared", "LiveSession", session.Id, reason, before, at: now);
            await db.SaveChangesAsync(ct);
        }
        return await SessionResultAsync(db, session.Id, now, ct);
    }

    // ------------------------------------------------------------------------------------------ enrollments

    private sealed class EnrollmentRow
    {
        public Enrollment Enrollment { get; init; } = null!;
        public ClassBatch Batch { get; init; } = null!;
        public ClassOffering Class { get; init; } = null!;
        public string StudentCode { get; init; } = "";
        public string StudentName { get; init; } = "";
    }

    private static IQueryable<EnrollmentRow> EnrollmentQuery(URGuruDbContext db) =>
        from e in db.Enrollments.AsNoTracking()
        join b in db.ClassBatches.AsNoTracking() on e.BatchId equals b.Id
        join c in db.ClassOfferings.AsNoTracking() on b.ClassOfferingId equals c.Id
        join sp in db.StudentProfiles.AsNoTracking() on e.StudentId equals sp.Id
        join u in db.Users.AsNoTracking() on sp.UserId equals u.Id
        select new EnrollmentRow { Enrollment = e, Batch = b, Class = c, StudentCode = sp.StudentCode, StudentName = u.FullName };

    private static async Task<List<AdminEnrollmentRow>> EnrollmentRowsAsync(URGuruDbContext db, List<EnrollmentRow> rows,
        CancellationToken ct)
    {
        var orderIds = rows.Where(r => r.Enrollment.OrderId != null).Select(r => r.Enrollment.OrderId!.Value).ToList();
        var paid = await db.Payments.AsNoTracking()
            .Where(p => orderIds.Contains(p.OrderId) && (p.Status == PaymentStatus.Completed || p.Status == PaymentStatus.Refunded))
            .Select(p => new { p.OrderId, p.Amount }).ToListAsync(ct);
        return rows.Select(r => new AdminEnrollmentRow(r.Enrollment.Id, r.Enrollment.StudentId, r.StudentCode, r.StudentName,
            r.Class.Id, r.Class.ClassCode, r.Class.Title, r.Batch.Id, r.Batch.BatchName, r.Batch.Status.ToString(),
            r.Enrollment.OnHoldAtUtc != null && r.Enrollment.Status == EnrollmentStatus.Active ? "OnHold" : r.Enrollment.Status.ToString(),
            r.Enrollment.EnrolledAtUtc, r.Enrollment.AccessStartsAtUtc, r.Enrollment.AccessEndsAtUtc, r.Enrollment.OrderId,
            paid.Where(x => x.OrderId == r.Enrollment.OrderId).Select(x => (decimal?)x.Amount).FirstOrDefault(),
            r.Enrollment.OnHoldAtUtc, r.Enrollment.HoldReason)).ToList();
    }

    private static async Task<IResult> Enrollments(int? page, int? pageSize, string? search, string? status,
        URGuruDbContext db, CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        if ((status is not null && status != "" && !EnrollmentFilters.Contains(status)) || search?.Length > 100)
            return ApiCommon.Problem(400, "Invalid filter");
        var q = EnrollmentQuery(db);
        if (ApiCommon.Clean(search) is { } s)
            q = q.Where(r => r.StudentName.Contains(s) || r.StudentCode.Contains(s) || r.Class.Title.Contains(s) ||
                r.Class.ClassCode.Contains(s) || r.Batch.BatchName.Contains(s));
        q = status switch
        {
            "OnHold" => q.Where(r => r.Enrollment.Status == EnrollmentStatus.Active && r.Enrollment.OnHoldAtUtc != null),
            "Active" => q.Where(r => r.Enrollment.Status == EnrollmentStatus.Active && r.Enrollment.OnHoldAtUtc == null),
            "Pending" => q.Where(r => r.Enrollment.Status == EnrollmentStatus.Pending),
            "Completed" => q.Where(r => r.Enrollment.Status == EnrollmentStatus.Completed),
            "Cancelled" => q.Where(r => r.Enrollment.Status == EnrollmentStatus.Cancelled),
            "Refunded" => q.Where(r => r.Enrollment.Status == EnrollmentStatus.Refunded),
            _ => q
        };
        q = q.OrderByDescending(r => r.Enrollment.EnrolledAtUtc).ThenBy(r => r.Enrollment.Id);
        var total = await q.CountAsync(ct);
        var rows = await q.Skip((p - 1) * size).Take(size).ToListAsync(ct);
        return Results.Ok(new PagedResult<AdminEnrollmentRow>(await EnrollmentRowsAsync(db, rows, ct), p, size, total,
            (int)Math.Ceiling(total / (double)size)));
    }

    private static async Task<IResult> EnrollmentStats(URGuruDbContext db, CancellationToken ct)
    {
        var rows = await db.Enrollments.AsNoTracking().Select(e => new { e.Status, Held = e.OnHoldAtUtc != null }).ToListAsync(ct);
        return Results.Ok(new AdminEnrollmentStats(rows.Count,
            rows.Count(r => r.Status == EnrollmentStatus.Active && !r.Held), rows.Count(r => r.Status == EnrollmentStatus.Active && r.Held),
            rows.Count(r => r.Status == EnrollmentStatus.Pending),
            rows.Count(r => r.Status is EnrollmentStatus.Completed or EnrollmentStatus.Cancelled or EnrollmentStatus.Refunded)));
    }

    private static async Task<IResult> EnrollmentResultAsync(URGuruDbContext db, Guid id, CancellationToken ct) =>
        Results.Ok((await EnrollmentRowsAsync(db, await EnrollmentQuery(db).Where(r => r.Enrollment.Id == id).ToListAsync(ct), ct))[0]);

    private static async Task<Guid> StudentUserAsync(URGuruDbContext db, Guid studentProfileId, CancellationToken ct) =>
        await db.StudentProfiles.Where(s => s.Id == studentProfileId).Select(s => s.UserId).SingleAsync(ct);

    private static async Task<IResult> HoldEnrollment(Guid enrollmentId, AdminReasonRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (Reason(request.Reason) is not { } reason) return ReasonProblem();
        var enrollment = await db.Enrollments.Include(e => e.Batch).SingleOrDefaultAsync(e => e.Id == enrollmentId, ct);
        if (enrollment is null) return ApiCommon.NotFound("Enrollment");
        if (enrollment.Status != EnrollmentStatus.Active)
            return ApiCommon.Problem(409, "Enrollment not active", $"Only active enrollments can be put on hold (this one is {enrollment.Status}).");
        if (enrollment.OnHoldAtUtc is null)
        {
            var now = time.GetUtcNow();
            enrollment.OnHoldAtUtc = now;
            enrollment.HoldReason = reason;
            enrollment.UpdatedAtUtc = now;
            db.Notify(await StudentUserAsync(db, enrollment.StudentId, ct), "EnrollmentOnHold", "Class access paused",
                $"Your access to '{enrollment.Batch.BatchName}' is on hold. Reason: {reason}. Contact support if you have questions.",
                "Enrollment", enrollment.Id, now);
            db.Audit(principal.UserId(), "EnrollmentHeld", "Enrollment", enrollment.Id, reason, at: now);
            await db.SaveChangesAsync(ct);
        }
        return await EnrollmentResultAsync(db, enrollment.Id, ct);
    }

    private static async Task<IResult> ReleaseEnrollment(Guid enrollmentId, AdminReasonRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (Reason(request.Reason) is not { } reason) return ReasonProblem();
        var enrollment = await db.Enrollments.Include(e => e.Batch).SingleOrDefaultAsync(e => e.Id == enrollmentId, ct);
        if (enrollment is null) return ApiCommon.NotFound("Enrollment");
        if (enrollment.OnHoldAtUtc is not null)
        {
            var now = time.GetUtcNow();
            var before = new { enrollment.OnHoldAtUtc, enrollment.HoldReason };
            enrollment.OnHoldAtUtc = null;
            enrollment.HoldReason = null;
            enrollment.UpdatedAtUtc = now;
            db.Notify(await StudentUserAsync(db, enrollment.StudentId, ct), "EnrollmentReleased", "Class access restored",
                $"Your access to '{enrollment.Batch.BatchName}' has been restored.", "Enrollment", enrollment.Id, now);
            db.Audit(principal.UserId(), "EnrollmentReleased", "Enrollment", enrollment.Id, reason, before, at: now);
            await db.SaveChangesAsync(ct);
        }
        return await EnrollmentResultAsync(db, enrollment.Id, ct);
    }

    // ------------------------------------------------------------------------------------------ payments & refunds

    private static object PaymentState(Payment p) => new
    {
        p.Id, Status = p.Status.ToString(), p.FlaggedAtUtc, p.FlagReason, p.ReconciledAtUtc, p.ReconciledByAdminId
    };

    private static async Task<IResult> FlagPayment(Guid paymentId, AdminReasonRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (Reason(request.Reason) is not { } reason) return ReasonProblem();
        var payment = await db.Payments.SingleOrDefaultAsync(p => p.Id == paymentId, ct);
        if (payment is null) return ApiCommon.NotFound("Payment");
        var now = time.GetUtcNow();
        payment.FlaggedAtUtc = now;
        payment.FlagReason = reason;
        db.Audit(principal.UserId(), "PaymentFlagged", "Payment", payment.Id, reason, at: now);
        await db.SaveChangesAsync(ct);
        return Results.Ok(PaymentState(payment));
    }

    private static async Task<IResult> ClearPaymentFlag(Guid paymentId, AdminReasonRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (Reason(request.Reason) is not { } reason) return ReasonProblem();
        var payment = await db.Payments.SingleOrDefaultAsync(p => p.Id == paymentId, ct);
        if (payment is null) return ApiCommon.NotFound("Payment");
        if (payment.FlaggedAtUtc is not null)
        {
            var now = time.GetUtcNow();
            var before = new { payment.FlaggedAtUtc, payment.FlagReason };
            payment.FlaggedAtUtc = null;
            payment.FlagReason = null;
            db.Audit(principal.UserId(), "PaymentFlagCleared", "Payment", payment.Id, reason, before, at: now);
            await db.SaveChangesAsync(ct);
        }
        return Results.Ok(PaymentState(payment));
    }

    private static async Task<IResult> ReconcilePayment(Guid paymentId, ClaimsPrincipal principal, URGuruDbContext db,
        TimeProvider time, CancellationToken ct)
    {
        var payment = await db.Payments.SingleOrDefaultAsync(p => p.Id == paymentId, ct);
        if (payment is null) return ApiCommon.NotFound("Payment");
        if (payment.Status is not (PaymentStatus.Completed or PaymentStatus.Refunded))
            return ApiCommon.Problem(409, "Not settled", "Only settled (or refunded) payments can be reconciled.");
        if (payment.FlaggedAtUtc is not null)
            return ApiCommon.Problem(409, "Payment flagged", "Clear the review flag before reconciling.");
        if (payment.ReconciledAtUtc is null)
        {
            var now = time.GetUtcNow();
            payment.ReconciledAtUtc = now;
            payment.ReconciledByAdminId = principal.UserId();
            db.Audit(principal.UserId(), "PaymentReconciled", "Payment", payment.Id,
                $"Reconciled {payment.CurrencyCode} {payment.Amount:0.00} ({payment.ProviderTransactionId}).", at: now);
            await db.SaveChangesAsync(ct);
        }
        return Results.Ok(PaymentState(payment));
    }

    private static async Task<IResult> RequestRefundInformation(Guid refundId, RefundInformationRequest request,
        ClaimsPrincipal principal, URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (Reason(request.Message, 10, 400) is not { } message) return ReasonProblem(10, 400);
        var refund = await db.Refunds.SingleOrDefaultAsync(r => r.Id == refundId, ct);
        if (refund is null) return ApiCommon.NotFound("Refund");
        if (refund.Status != RefundStatus.Requested)
            return ApiCommon.Problem(409, "Not awaiting a decision", $"Refund is {refund.Status}.");
        var now = time.GetUtcNow();
        refund.Status = RefundStatus.InformationRequested;
        refund.InformationRequest = message;
        db.Notify(refund.RequestedByUserId, "RefundInformationRequested", "More information needed for your refund",
            $"Before we can decide your refund request we need: {message}", "Refund", refund.Id, now);
        db.Audit(principal.UserId(), "RefundInformationRequested", "Refund", refund.Id, message, at: now);
        await db.SaveChangesAsync(ct);
        return Results.Ok(Payments.PaymentEndpoints.ToRefund(refund));
    }

    private static async Task<IResult> ReplyRefundInformation(Guid refundId, RefundInformationReply request,
        ClaimsPrincipal principal, URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (Reason(request.Response, 10, 500) is not { } response) return ReasonProblem(10, 500);
        var userId = principal.UserId();
        var refund = await db.Refunds.SingleOrDefaultAsync(r => r.Id == refundId && r.RequestedByUserId == userId, ct);
        if (refund is null) return ApiCommon.NotFound("Refund");
        if (refund.Status != RefundStatus.InformationRequested)
            return ApiCommon.Problem(409, "No information requested", $"Refund is {refund.Status}.");
        var now = time.GetUtcNow();
        refund.Status = RefundStatus.Requested;
        refund.InformationRequest = ApiCommon.Truncate($"{refund.InformationRequest}\n\nStudent reply: {response}", 1000);
        db.Audit(userId, "RefundInformationProvided", "Refund", refund.Id, response, at: now);
        await db.SaveChangesAsync(ct);
        return Results.Ok(Payments.PaymentEndpoints.ToRefund(refund));
    }

    // ------------------------------------------------------------------------------------------ content escalation

    private static async Task<IResult> EscalateReport(Guid reportId, EscalateReportRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (Reason(request.Reason) is not { } reason) return ReasonProblem();
        var report = await db.ForumReports.Include(r => r.ForumPost).Include(r => r.ForumComment)
            .SingleOrDefaultAsync(r => r.Id == reportId, ct);
        if (report is null) return ApiCommon.NotFound("Report");
        var existing = await db.AuditLogs.AsNoTracking()
            .Where(a => a.ActionType == "ContentReportEscalated" && a.EntityId == reportId.ToString())
            .Select(a => a.AfterData).FirstOrDefaultAsync(ct);
        if (existing is not null)
            return ApiCommon.Problem(409, "Already escalated", "This report already has a support case.");
        var now = time.GetUtcNow();
        var actor = principal.UserId()!.Value;
        var content = report.ForumPost is { } post ? $"Post \"{post.Title}\": {post.Content}" : $"Comment: {report.ForumComment?.Content}";
        var supportCase = new SupportCase
        {
            Id = Guid.NewGuid(), ReporterUserId = report.ReportedByUserId,
            CaseType = request.Safeguarding ? SupportCaseType.Safeguarding : SupportCaseType.Complaint,
            Priority = request.Safeguarding ? SupportCasePriority.Critical : SupportCasePriority.High,
            Subject = ApiCommon.Truncate($"Escalated community report: {report.Reason}", 200),
            Description = ApiCommon.Truncate($"Escalated from content moderation by an admin.\n\nReport reason: {report.Reason}\n\n" +
                $"Reported content:\n{content}\n\nEscalation note: {reason}", 4000),
            Status = SupportCaseStatus.Escalated, AssignedAdminId = actor, CreatedAtUtc = now, UpdatedAtUtc = now
        };
        db.SupportCases.Add(supportCase);
        db.SupportCaseActions.Add(new SupportCaseAction
        {
            Id = Guid.NewGuid(), SupportCaseId = supportCase.Id, ActorUserId = actor, ActionType = "Escalated",
            Notes = reason, CreatedAtUtc = now
        });
        if (report.Status == ForumReportStatus.Pending)
        {
            report.Status = ForumReportStatus.Reviewed;
            report.ReviewedByAdminId = actor;
            report.ReviewedAtUtc = now;
        }
        db.Audit(actor, "ContentReportEscalated", "ForumReport", report.Id, reason, after: new { SupportCaseId = supportCase.Id }, at: now);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/admin/support/cases/{supportCase.Id}", new EscalateReportResponse(supportCase.Id));
    }

    // ------------------------------------------------------------------------------------------ guardians

    private static async Task<IResult> SuspendGuardian(Guid guardianId, AdminReasonRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (Reason(request.Reason) is not { } reason) return ReasonProblem();
        var guardian = await db.GuardianContacts.SingleOrDefaultAsync(g => g.Id == guardianId && g.RemovedAtUtc == null, ct);
        if (guardian is null) return ApiCommon.NotFound("Guardian");
        var now = time.GetUtcNow();
        if (guardian.SuspendedAtUtc is null)
        {
            guardian.SuspendedAtUtc = now;
            guardian.SuspensionReason = reason;
            db.Audit(principal.UserId(), "GuardianSuspended", "GuardianContact", guardian.Id, reason, at: now);
            await db.SaveChangesAsync(ct);
        }
        return Results.Ok(new { guardian.Id, guardian.SuspendedAtUtc, guardian.SuspensionReason });
    }

    private static async Task<IResult> ReactivateGuardian(Guid guardianId, AdminReasonRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (Reason(request.Reason) is not { } reason) return ReasonProblem();
        var guardian = await db.GuardianContacts.SingleOrDefaultAsync(g => g.Id == guardianId && g.RemovedAtUtc == null, ct);
        if (guardian is null) return ApiCommon.NotFound("Guardian");
        if (guardian.SuspendedAtUtc is not null)
        {
            var now = time.GetUtcNow();
            guardian.SuspendedAtUtc = null;
            guardian.SuspensionReason = null;
            db.Audit(principal.UserId(), "GuardianReactivated", "GuardianContact", guardian.Id, reason, at: now);
            await db.SaveChangesAsync(ct);
        }
        return Results.Ok(new { guardian.Id, guardian.SuspendedAtUtc, guardian.SuspensionReason });
    }

    // ------------------------------------------------------------------------------------------ course review

    private static async Task<IResult> RequestClassChanges(Guid classId, AdminReasonRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (Reason(request.Reason, 10, 1000) is not { } reason) return ReasonProblem(10, 1000);
        var cls = await db.ClassOfferings.SingleOrDefaultAsync(c => c.Id == classId, ct);
        if (cls is null) return ApiCommon.NotFound("Class");
        if (cls.Status == ClassStatus.Archived) return ApiCommon.Problem(409, "Class archived");
        var now = time.GetUtcNow();
        cls.ChangesRequested = reason;
        cls.ChangesRequestedAtUtc = now;
        cls.UpdatedAtUtc = now;
        var tutorUser = await db.TeacherProfiles.Where(t => t.Id == cls.TeacherProfileId).Select(t => t.UserId).SingleAsync(ct);
        db.Notify(tutorUser, "ClassChangesRequested", $"Changes requested: {cls.Title}",
            $"UR GURU reviewed your course and asks for these changes before it can be published: {reason}",
            "ClassOffering", cls.Id, now);
        db.Audit(principal.UserId(), "ClassChangesRequested", "ClassOffering", cls.Id, reason, at: now);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { cls.Id, Status = cls.Status.ToString(), cls.ChangesRequested, cls.ChangesRequestedAtUtc });
    }

    // ------------------------------------------------------------------------------------------ tutor closure

    private static async Task<IResult> CloseTutor(Guid tutorId, AdminReasonRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, UserManager<ApplicationUser> users, TimeProvider time, CancellationToken ct)
    {
        if (Reason(request.Reason) is not { } reason) return ReasonProblem();
        var tutor = await db.TeacherProfiles.SingleOrDefaultAsync(t => t.Id == tutorId, ct);
        if (tutor is null) return ApiCommon.NotFound("Tutor");
        if (tutor.ClosedAtUtc is not null) return Results.Ok(new { tutor.Id, tutor.ClosedAtUtc, tutor.ClosureReason });
        var now = time.GetUtcNow();
        var running = await db.EntitledEnrollments(now)
            .Where(e => e.Batch.ClassOffering.TeacherProfileId == tutorId &&
                        (e.Batch.Status == BatchStatus.Scheduled || e.Batch.Status == BatchStatus.Ongoing))
            .Select(e => e.Batch.BatchName).Distinct().ToListAsync(ct);
        if (running.Count > 0)
            return ApiCommon.Problem(409, "Tutor has running batches",
                $"Complete or cancel these batches first (students are enrolled): {string.Join(", ", running.Take(5))}.");
        var user = await db.Users.SingleAsync(u => u.Id == tutor.UserId, ct);
        tutor.ClosedAtUtc = now;
        tutor.ClosureReason = reason;
        tutor.IsPubliclyListed = false;
        user.IsActive = false;
        user.SuspendedAtUtc ??= now;
        user.SuspensionReason = ApiCommon.Truncate($"Account closed: {reason}", 500);
        foreach (var session in await db.UserSessions.Where(s => s.UserId == user.Id && s.RevokedAtUtc == null).ToListAsync(ct))
            session.RevokedAtUtc = now;
        var archived = 0;
        foreach (var cls in await db.ClassOfferings.Where(c => c.TeacherProfileId == tutorId && c.Status != ClassStatus.Archived)
                     .ToListAsync(ct))
        {
            cls.Status = ClassStatus.Archived;
            cls.UpdatedAtUtc = now;
            archived++;
        }
        foreach (var batch in await db.ClassBatches.Where(b => b.ClassOffering.TeacherProfileId == tutorId &&
                     (b.Status == BatchStatus.Draft || b.Status == BatchStatus.Scheduled)).ToListAsync(ct))
        {
            batch.Status = BatchStatus.Cancelled;
            batch.UpdatedAtUtc = now;
        }
        db.Audit(principal.UserId(), "TutorAccountClosed", "TeacherProfile", tutor.Id, reason,
            after: new { tutor.ClosedAtUtc, ArchivedClasses = archived }, at: now);
        await db.SaveChangesAsync(ct);
        await users.UpdateSecurityStampAsync(user);
        return Results.Ok(new { tutor.Id, tutor.ClosedAtUtc, tutor.ClosureReason, ArchivedClasses = archived });
    }
}
