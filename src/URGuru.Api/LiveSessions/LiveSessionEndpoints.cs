using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Common;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Security;
using URGuru.Integrations.Abstractions;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.LiveSessions.Domain;

namespace URGuru.Api.LiveSessions;

public sealed record CreateLiveSessionRequest(string Title, string? Description,
    DateTimeOffset ScheduledStartAtUtc, DateTimeOffset ScheduledEndAtUtc);
public sealed record UpdateLiveSessionRequest(string? Title, string? Description,
    DateTimeOffset? ScheduledStartAtUtc, DateTimeOffset? ScheduledEndAtUtc, string? Reason);
public sealed record CancelLiveSessionRequest(string Reason);
public sealed record LiveSessionResponse(Guid Id, Guid BatchId, string Title, string Description,
    DateTimeOffset ScheduledStartAtUtc, DateTimeOffset ScheduledEndAtUtc, string Status,
    DateTimeOffset? ActualStartAtUtc, DateTimeOffset? ActualEndAtUtc, DateTimeOffset? CancelledAtUtc,
    string? CancellationReason);
public sealed record JoinLiveSessionResponse(Guid SessionId, string Role, string Provider, string Token,
    string JoinUrl, DateTimeOffset ExpiresAtUtc);
public sealed record LiveProviderEvent(string EventId, string EventType, string RoomId, string? ParticipantId,
    DateTimeOffset OccurredAtUtc);
public sealed record SessionAttendanceRow(Guid StudentId, string StudentName, bool Attended,
    DateTimeOffset? FirstJoinedAtUtc, DateTimeOffset? LastLeftAtUtc, int TotalDurationSeconds, int JoinCount);
public sealed record SessionAttendanceResponse(Guid SessionId, string Status, int EntitledStudents,
    int AttendedStudents, IReadOnlyList<SessionAttendanceRow> Students);

public static class LiveSessionEndpoints
{
    public static readonly TimeSpan JoinOpensBefore = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan JoinClosesAfterEnd = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan MaxSessionLength = TimeSpan.FromHours(6);

    public static IEndpointRouteBuilder MapLiveSessionEndpoints(this IEndpointRouteBuilder app)
    {
        var teacher = app.MapGroup("/api/v1/teacher").WithTags("Live Classes").NoStore()
            .RequireAuthorization(AuthorizationPolicies.ApprovedTeacher);
        teacher.MapPost("/batches/{batchId:guid}/sessions", Schedule)
            .Produces<LiveSessionResponse>(201).ProducesProblem(400).Produces(401).Produces(403)
            .ProducesProblem(404).ProducesProblem(409).WithSummary("Schedule live class");
        teacher.MapPatch("/sessions/{sessionId:guid}", Update)
            .Produces<LiveSessionResponse>(200).ProducesProblem(400).Produces(401).Produces(403)
            .ProducesProblem(404).ProducesProblem(409).WithSummary("Update / reschedule session");
        teacher.MapPost("/sessions/{sessionId:guid}/cancel", Cancel)
            .Produces<LiveSessionResponse>(200).ProducesProblem(400).Produces(401).Produces(403)
            .ProducesProblem(404).ProducesProblem(409).WithSummary("Cancel session");
        teacher.MapGet("/sessions/{sessionId:guid}/attendance", Attendance)
            .Produces<SessionAttendanceResponse>(200).Produces(401).Produces(403).ProducesProblem(404)
            .WithSummary("Get teacher attendance");

        var shared = app.MapGroup("/api/v1").WithTags("Live Classes").NoStore();
        shared.MapGet("/batches/{batchId:guid}/sessions", List)
            .RequireAuthorization(AuthorizationPolicies.ActiveUser)
            .Produces<IReadOnlyList<LiveSessionResponse>>(200).Produces(401).ProducesProblem(404)
            .WithSummary("List batch sessions")
            .WithDescription("Owner teacher, entitled students and admins only. Others receive 404.");
        shared.MapPost("/sessions/{sessionId:guid}/join", Join)
            .RequireAuthorization(AuthorizationPolicies.ActiveUser)
            .Produces<JoinLiveSessionResponse>(200).Produces(401).ProducesProblem(404).ProducesProblem(409)
            .ProducesProblem(503).WithSummary("Issue secure live join credentials");
        shared.MapPost("/live/provider/events", ProviderEvent).AllowAnonymous()
            .Produces(200).ProducesProblem(400).Produces(401).ProducesProblem(503)
            .WithSummary("Receive authenticated provider events")
            .WithDescription("Signed with X-Live-Signature (HMAC-SHA256 of raw body). Join/leave recording is idempotent.");
        return app;
    }

    internal static LiveSessionResponse ToResponse(LiveSession s) => new(s.Id, s.BatchId, s.Title, s.Description,
        s.ScheduledStartAtUtc, s.ScheduledEndAtUtc, s.Status.ToString(), s.ActualStartAtUtc, s.ActualEndAtUtc,
        s.CancelledAtUtc, s.CancellationReason);

    private static string? ValidateWindow(DateTimeOffset start, DateTimeOffset end, DateTimeOffset now, ClassBatch batch)
    {
        if (start <= now) return "Session must start in the future.";
        if (end <= start) return "Session end must be after its start.";
        if (end - start > MaxSessionLength) return "Session cannot be longer than 6 hours.";
        var batchStart = new DateTimeOffset(batch.StartsOn.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(-1);
        var batchEnd = new DateTimeOffset(batch.EndsOn.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(2);
        if (start < batchStart || end > batchEnd) return "Session must fall within the batch date range.";
        return null;
    }

    private static Task<bool> OverlapsAsync(URGuruDbContext db, Guid batchId, Guid? excludeId, DateTimeOffset start,
        DateTimeOffset end, CancellationToken ct) =>
        db.LiveSessions.AnyAsync(s => s.BatchId == batchId && s.Id != excludeId &&
            (s.Status == LiveSessionStatus.Scheduled || s.Status == LiveSessionStatus.Active) &&
            s.ScheduledStartAtUtc < end && start < s.ScheduledEndAtUtc, ct);

    internal static async Task<List<Guid>> EntitledStudentUserIdsAsync(URGuruDbContext db, Guid batchId,
        DateTimeOffset now, CancellationToken ct) =>
        await (from e in db.EntitledEnrollments(now)
               join sp in db.StudentProfiles on e.StudentId equals sp.Id
               where e.BatchId == batchId
               select sp.UserId).Distinct().ToListAsync(ct);

    private static async Task<(LiveSession? Session, ClassBatch? Batch)> OwnedSessionAsync(URGuruDbContext db,
        ClaimsPrincipal principal, Guid sessionId, CancellationToken ct)
    {
        if (principal.UserId() is not { } userId) return (null, null);
        var teacher = await db.ApprovedTeacherAsync(userId, ct);
        if (teacher is null) return (null, null);
        var session = await db.LiveSessions.SingleOrDefaultAsync(s => s.Id == sessionId, ct);
        if (session is null) return (null, null);
        var batch = await db.ClassBatches.Include(b => b.ClassOffering)
            .SingleOrDefaultAsync(b => b.Id == session.BatchId && b.ClassOffering.TeacherProfileId == teacher.Id, ct);
        return batch is null ? (null, null) : (session, batch);
    }

    private static async Task<IResult> Schedule(Guid batchId, CreateLiveSessionRequest request,
        ClaimsPrincipal principal, URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (principal.UserId() is not { } userId) return Results.Unauthorized();
        var teacher = await db.ApprovedTeacherAsync(userId, ct);
        if (teacher is null) return ApiCommon.NotFound("Batch");
        var batch = await db.ClassBatches.Include(b => b.ClassOffering)
            .SingleOrDefaultAsync(b => b.Id == batchId && b.ClassOffering.TeacherProfileId == teacher.Id, ct);
        if (batch is null) return ApiCommon.NotFound("Batch");
        var (problem, session) = await CreateSessionAsync(db, batch, request, userId, time.GetUtcNow(), ct);
        return problem ?? Results.Created($"/api/v1/teacher/sessions/{session!.Id}", ToResponse(session));
    }

    /// <summary>
    /// Shared creation rules for tutor- and admin-scheduled sessions: batch must be Scheduled/Ongoing, time inside the
    /// batch dates, no overlap. Entitled students are notified; the change is audited (actor = tutor or admin).
    /// </summary>
    internal static async Task<(IResult? Problem, LiveSession? Session)> CreateSessionAsync(URGuruDbContext db, ClassBatch batch,
        CreateLiveSessionRequest request, Guid? actor, DateTimeOffset now, CancellationToken ct)
    {
        var batchId = batch.Id;
        var title = ApiCommon.Clean(request.Title);
        if (title is null || title.Length > 200 || request.Description?.Length > 2000)
            return (ApiCommon.Problem(400, "Invalid session", "Title (max 200) is required; description max 2000."), null);
        if (batch.Status is not (BatchStatus.Scheduled or BatchStatus.Ongoing))
            return (ApiCommon.Problem(409, "Batch not schedulable", "Sessions can only be added to Scheduled or Ongoing batches."), null);
        var start = request.ScheduledStartAtUtc.ToUniversalTime();
        var end = request.ScheduledEndAtUtc.ToUniversalTime();
        if (ValidateWindow(start, end, now, batch) is { } error) return (ApiCommon.Problem(400, "Invalid session time", error), null);
        if (await OverlapsAsync(db, batchId, null, start, end, ct))
            return (ApiCommon.Problem(409, "Schedule conflict", "Another session of this batch overlaps that time."), null);

        var session = new LiveSession
        {
            Id = Guid.NewGuid(), BatchId = batchId, Title = title, Description = request.Description?.Trim() ?? "",
            ScheduledStartAtUtc = start, ScheduledEndAtUtc = end, ProviderName = "Pending", CreatedAtUtc = now
        };
        db.LiveSessions.Add(session);
        foreach (var studentUser in await EntitledStudentUserIdsAsync(db, batchId, now, ct))
            db.Notify(studentUser, "LiveSessionScheduled", $"New live class: {title}",
                $"A live class for '{batch.BatchName}' is scheduled at {start:yyyy-MM-dd HH:mm} UTC.",
                "LiveSession", session.Id, now);
        db.Audit(actor, "LiveSessionScheduled", "LiveSession", session.Id, $"Session '{title}' scheduled.",
            after: ToResponse(session), at: now);
        await db.SaveChangesAsync(ct);
        return (null, session);
    }

    private static async Task<IResult> Update(Guid sessionId, UpdateLiveSessionRequest request,
        ClaimsPrincipal principal, URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        var (session, batch) = await OwnedSessionAsync(db, principal, sessionId, ct);
        if (session is null || batch is null) return ApiCommon.NotFound("Session");
        if (session.Status != LiveSessionStatus.Scheduled)
            return ApiCommon.Problem(409, "Session not editable", "Only Scheduled sessions can be changed.");
        var now = time.GetUtcNow();
        var before = ToResponse(session);
        var title = request.Title is null ? session.Title : ApiCommon.Clean(request.Title);
        if (title is null || title.Length > 200 || request.Description?.Length > 2000)
            return ApiCommon.Problem(400, "Invalid session", "Title (max 200) is required; description max 2000.");
        var start = request.ScheduledStartAtUtc?.ToUniversalTime() ?? session.ScheduledStartAtUtc;
        var end = request.ScheduledEndAtUtc?.ToUniversalTime() ?? session.ScheduledEndAtUtc;
        var timeChanged = start != session.ScheduledStartAtUtc || end != session.ScheduledEndAtUtc;
        var reason = ApiCommon.Clean(request.Reason);
        if (timeChanged)
        {
            if (reason is null || reason.Length > 500)
                return ApiCommon.Problem(400, "Reason required", "A reason (max 500) is required to reschedule.");
            if (ValidateWindow(start, end, now, batch) is { } error)
                return ApiCommon.Problem(400, "Invalid session time", error);
            if (await OverlapsAsync(db, session.BatchId, session.Id, start, end, ct))
                return ApiCommon.Problem(409, "Schedule conflict", "Another session of this batch overlaps that time.");
        }
        session.Title = title;
        if (request.Description is not null) session.Description = request.Description.Trim();
        session.ScheduledStartAtUtc = start;
        session.ScheduledEndAtUtc = end;
        session.UpdatedAtUtc = now;
        if (timeChanged)
            foreach (var studentUser in await EntitledStudentUserIdsAsync(db, session.BatchId, now, ct))
                db.Notify(studentUser, "LiveSessionRescheduled", $"Live class rescheduled: {title}",
                    $"New time: {start:yyyy-MM-dd HH:mm} UTC. Reason: {reason}", "LiveSession", session.Id, now);
        db.Audit(principal.UserId(), timeChanged ? "LiveSessionRescheduled" : "LiveSessionUpdated", "LiveSession",
            session.Id, reason ?? "Session details updated.", before, ToResponse(session), now);
        await db.SaveChangesAsync(ct);
        return Results.Ok(ToResponse(session));
    }

    private static async Task<IResult> Cancel(Guid sessionId, CancelLiveSessionRequest request,
        ClaimsPrincipal principal, URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        var (session, _) = await OwnedSessionAsync(db, principal, sessionId, ct);
        if (session is null) return ApiCommon.NotFound("Session");
        var reason = ApiCommon.Clean(request.Reason);
        if (reason is null || reason.Length > 500)
            return ApiCommon.Problem(400, "Reason required", "A cancellation reason (max 500) is required.");
        if (session.Status == LiveSessionStatus.Cancelled) return Results.Ok(ToResponse(session));
        if (session.Status != LiveSessionStatus.Scheduled)
            return ApiCommon.Problem(409, "Session not cancellable", "Only Scheduled sessions can be cancelled.");
        var now = time.GetUtcNow();
        var before = ToResponse(session);
        session.Status = LiveSessionStatus.Cancelled;
        session.CancelledAtUtc = now;
        session.CancellationReason = reason;
        session.UpdatedAtUtc = now;
        foreach (var studentUser in await EntitledStudentUserIdsAsync(db, session.BatchId, now, ct))
            db.Notify(studentUser, "LiveSessionCancelled", $"Live class cancelled: {session.Title}",
                $"The class scheduled at {session.ScheduledStartAtUtc:yyyy-MM-dd HH:mm} UTC was cancelled. Reason: {reason}",
                "LiveSession", session.Id, now);
        db.Audit(principal.UserId(), "LiveSessionCancelled", "LiveSession", session.Id, reason, before,
            ToResponse(session), now);
        await db.SaveChangesAsync(ct);
        return Results.Ok(ToResponse(session));
    }

    private static async Task<IResult> List(Guid batchId, string? status, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (principal.UserId() is not { } userId) return Results.Unauthorized();
        if (!ApiCommon.TryParseEnum<LiveSessionStatus>(status, out var statusFilter))
            return ApiCommon.Problem(400, "Invalid status");
        var now = time.GetUtcNow();
        var allowed = principal.IsAdmin();
        if (!allowed && await db.ApprovedTeacherAsync(userId, ct) is { } teacher)
            allowed = await db.TeacherOwnsBatchAsync(teacher.Id, batchId, ct);
        if (!allowed && await db.StudentProfileAsync(userId, ct) is { } student)
            allowed = await db.IsEntitledAsync(student.Id, batchId, now, ct);
        if (!allowed) return ApiCommon.NotFound("Batch");
        var rows = await db.LiveSessions.AsNoTracking()
            .Where(s => s.BatchId == batchId && (statusFilter == null || s.Status == statusFilter))
            .OrderBy(s => s.ScheduledStartAtUtc).ThenBy(s => s.Id).Take(500).ToListAsync(ct);
        return Results.Ok(rows.Select(ToResponse).ToList());
    }

    private static async Task<IResult> Join(Guid sessionId, ClaimsPrincipal principal, URGuruDbContext db,
        ILiveVideoProvider provider, TimeProvider time, CancellationToken ct)
    {
        if (principal.UserId() is not { } userId) return Results.Unauthorized();
        var session = await db.LiveSessions.SingleOrDefaultAsync(s => s.Id == sessionId, ct);
        if (session is null) return ApiCommon.NotFound("Session");
        var now = time.GetUtcNow();
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId, ct);

        LiveParticipantRole role;
        string participantId;
        var teacher = await db.ApprovedTeacherAsync(userId, ct);
        if (teacher is not null && await db.TeacherOwnsBatchAsync(teacher.Id, session.BatchId, ct))
        {
            role = LiveParticipantRole.Host;
            participantId = $"t-{teacher.Id:N}";
        }
        else if (await db.StudentProfileAsync(userId, ct) is { } student &&
                 (await db.IsEntitledAsync(student.Id, session.BatchId, now, ct) ||
                  // Free trial: a confirmed booking admits the student to that one session.
                  await db.TrialBookings.AnyAsync(t => t.StudentId == student.Id && t.LiveSessionId == session.Id &&
                      t.Status == URGuru.Modules.Classes.Domain.TrialBookingStatus.Confirmed, ct)))
        {
            role = LiveParticipantRole.Attendee;
            participantId = $"s-{student.Id:N}";
        }
        else return ApiCommon.NotFound("Session");

        if (session.Status is LiveSessionStatus.Cancelled or LiveSessionStatus.Completed)
            return ApiCommon.Problem(409, "Session closed", $"Session is {session.Status}.");
        if (now < session.ScheduledStartAtUtc - JoinOpensBefore || now > session.ScheduledEndAtUtc + JoinClosesAfterEnd)
            return ApiCommon.Problem(409, "Outside join window",
                "Joining opens 15 minutes before the start and closes 15 minutes after the end.");
        if (role == LiveParticipantRole.Attendee && session.Status != LiveSessionStatus.Active)
            return ApiCommon.Problem(409, "Waiting for host", "Students can join once the teacher has started the class.");
        if (!provider.IsAvailable)
            return ApiCommon.Problem(503, "Live provider unavailable", "No live classroom provider is configured.");

        if (string.IsNullOrEmpty(session.ProviderSessionId))
        {
            session.ProviderSessionId = await provider.EnsureRoomAsync(session.Id, ct);
            session.ProviderName = provider.ProviderName;
        }
        if (role == LiveParticipantRole.Host && session.Status == LiveSessionStatus.Scheduled)
        {
            session.Status = LiveSessionStatus.Active;
            session.ActualStartAtUtc = now;
        }
        session.UpdatedAtUtc = now;
        await db.SaveChangesAsync(ct);
        var credential = provider.IssueJoinCredential(session.ProviderSessionId!, participantId, user.FullName, role,
            session.ScheduledEndAtUtc + JoinClosesAfterEnd);
        return Results.Ok(new JoinLiveSessionResponse(session.Id, role.ToString(), provider.ProviderName,
            credential.Token, credential.JoinUrl, credential.ExpiresAtUtc));
    }

    private static async Task<IResult> ProviderEvent(HttpRequest request, URGuruDbContext db,
        ILiveVideoProvider provider, TimeProvider time, CancellationToken ct)
    {
        if (!provider.IsAvailable) return ApiCommon.Problem(503, "Live provider unavailable");
        using var reader = new StreamReader(request.Body);
        var raw = await reader.ReadToEndAsync(ct);
        if (raw.Length > 64 * 1024) return ApiCommon.Problem(400, "Payload too large");
        if (!provider.VerifyWebhookSignature(raw, request.Headers["X-Live-Signature"].FirstOrDefault()))
            return Results.Unauthorized();
        LiveProviderEvent? evt;
        try { evt = JsonSerializer.Deserialize<LiveProviderEvent>(raw, new JsonSerializerOptions(JsonSerializerDefaults.Web)); }
        catch (JsonException) { evt = null; }
        if (evt is null || string.IsNullOrWhiteSpace(evt.RoomId) || string.IsNullOrWhiteSpace(evt.EventType))
            return ApiCommon.Problem(400, "Malformed event");

        var session = await db.LiveSessions.SingleOrDefaultAsync(s => s.ProviderSessionId == evt.RoomId, ct);
        if (session is null) return Results.Ok(new { status = "ignored", reason = "unknown room" });
        var at = evt.OccurredAtUtc == default ? time.GetUtcNow() : evt.OccurredAtUtc.ToUniversalTime();

        switch (evt.EventType)
        {
            case "participant_joined":
            case "participant_left":
            {
                if (evt.ParticipantId is null || !evt.ParticipantId.StartsWith("s-", StringComparison.Ordinal) ||
                    !Guid.TryParseExact(evt.ParticipantId[2..], "N", out var studentId))
                    return Results.Ok(new { status = "ignored", reason = "not a student participant" });
                var open = await db.LiveAttendances.Where(a => a.LiveSessionId == session.Id &&
                        a.StudentId == studentId && a.LeftAtUtc == null)
                    .OrderByDescending(a => a.JoinedAtUtc).FirstOrDefaultAsync(ct);
                if (evt.EventType == "participant_joined")
                {
                    if (open is not null) return Results.Ok(new { status = "ignored", reason = "already joined" });
                    if (!await db.StudentProfiles.AnyAsync(s => s.Id == studentId, ct))
                        return Results.Ok(new { status = "ignored", reason = "unknown student" });
                    db.LiveAttendances.Add(new LiveAttendance
                    {
                        Id = Guid.NewGuid(), LiveSessionId = session.Id, StudentId = studentId,
                        JoinedAtUtc = at, ProviderParticipantId = evt.ParticipantId
                    });
                }
                else
                {
                    if (open is null || at < open.JoinedAtUtc)
                        return Results.Ok(new { status = "ignored", reason = "no open attendance" });
                    open.LeftAtUtc = at;
                    open.DurationSeconds = (int)(at - open.JoinedAtUtc).TotalSeconds;
                }
                break;
            }
            case "room_finished":
            {
                if (session.Status == LiveSessionStatus.Completed)
                    return Results.Ok(new { status = "ignored", reason = "already completed" });
                session.Status = LiveSessionStatus.Completed;
                session.ActualStartAtUtc ??= session.ScheduledStartAtUtc;
                session.ActualEndAtUtc = at;
                session.UpdatedAtUtc = time.GetUtcNow();
                foreach (var open in await db.LiveAttendances
                             .Where(a => a.LiveSessionId == session.Id && a.LeftAtUtc == null).ToListAsync(ct))
                {
                    open.LeftAtUtc = at;
                    open.DurationSeconds = Math.Max(0, (int)(at - open.JoinedAtUtc).TotalSeconds);
                }
                break;
            }
            default:
                return Results.Ok(new { status = "ignored", reason = "unsupported event type" });
        }
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { status = "processed" });
    }

    private static async Task<IResult> Attendance(Guid sessionId, ClaimsPrincipal principal, URGuruDbContext db,
        TimeProvider time, CancellationToken ct)
    {
        var (session, _) = await OwnedSessionAsync(db, principal, sessionId, ct);
        if (session is null) return ApiCommon.NotFound("Session");
        var now = time.GetUtcNow();
        var roster = await (from e in db.Enrollments.AsNoTracking()
                            join sp in db.StudentProfiles.AsNoTracking() on e.StudentId equals sp.Id
                            join u in db.Users.AsNoTracking() on sp.UserId equals u.Id
                            where e.BatchId == session.BatchId &&
                                  (e.Status == EnrollmentStatus.Active || e.Status == EnrollmentStatus.Completed)
                            select new { sp.Id, u.FullName }).Distinct().ToListAsync(ct);
        var records = await db.LiveAttendances.AsNoTracking().Where(a => a.LiveSessionId == session.Id)
            .ToListAsync(ct);
        var rows = roster.Select(r =>
        {
            var mine = records.Where(a => a.StudentId == r.Id).ToList();
            var total = mine.Sum(a => a.DurationSeconds ??
                (int)Math.Max(0, ((session.ActualEndAtUtc ?? now) - a.JoinedAtUtc).TotalSeconds));
            return new SessionAttendanceRow(r.Id, r.FullName, mine.Count > 0,
                mine.Count > 0 ? mine.Min(a => a.JoinedAtUtc) : null,
                mine.Where(a => a.LeftAtUtc != null).Select(a => a.LeftAtUtc).DefaultIfEmpty(null).Max(),
                total, mine.Count);
        }).OrderBy(r => r.StudentName).ToList();
        return Results.Ok(new SessionAttendanceResponse(session.Id, session.Status.ToString(), rows.Count,
            rows.Count(r => r.Attended), rows));
    }
}
