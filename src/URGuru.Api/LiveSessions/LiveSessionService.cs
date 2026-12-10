using System.Data;
using System.Security.Claims;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Core;
using URGuru.Integrations.Abstractions;
using URGuru.Integrations.LiveClasses;
using URGuru.Modules.AuditReporting.Domain;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.LiveSessions.Domain;
using URGuru.Modules.Notifications.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.LiveSessions;

public sealed class LiveSessionService(
    URGuruDbContext db,
    ILiveVideoProvider liveProvider,
    IOptions<LiveKitOptions> liveKitOptions,
    IClock clock,
    ILogger<LiveSessionService> logger)
{
    private static readonly string[] TeacherPublishSources =
        ["camera", "microphone", "screen_share", "screen_share_audio"];

    private static readonly string[] StudentDefaultPublishSources =
        ["camera", "microphone"];

    private static readonly string[] StudentScreenSharePublishSources =
        ["camera", "microphone", "screen_share", "screen_share_audio"];

    private static readonly TimeZoneInfo ColomboTimeZone = ResolveColomboTimeZone();
    private readonly LiveKitOptions _options = liveKitOptions.Value;

    public static string GetDeterministicRoomName(Guid sessionId) => $"urguru-session-{sessionId:N}";
    public static string GetTeacherIdentity(Guid teacherProfileId) => $"t_{teacherProfileId:N}";
    public static string GetStudentIdentity(Guid studentProfileId) => $"s_{studentProfileId:N}";

    public async Task<IResult> ScheduleSessionAsync(
        Guid batchId,
        ClaimsPrincipal principal,
        ScheduleLiveSessionRequest request,
        CancellationToken ct)
    {
        if (!TryGetUserId(principal, out var userId))
        {
            return UnauthorizedProblem();
        }

        var teacher = await db.TeacherProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.UserId == userId && t.VerificationStatus == VerificationStatus.Approved, ct);
        if (teacher is null)
        {
            return NotFoundProblem("Batch not found.");
        }

        var title = request.Title?.Trim() ?? string.Empty;
        var description = request.Description?.Trim() ?? string.Empty;
        if (title.Length is < 3 or > 200)
        {
            return BadRequestProblem("Title must be between 3 and 200 characters.");
        }
        if (description.Length > 1000)
        {
            return BadRequestProblem("Description cannot exceed 1000 characters.");
        }

        var nowUtc = clock.UtcNow;
        if (!ValidateSessionWindow(request.ScheduledStartAtUtc, request.ScheduledEndAtUtc, nowUtc, out var timeError))
        {
            return BadRequestProblem(timeError!);
        }

        await using var tx = await StartSerializableOrDefaultTxAsync(ct);

        var batch = await (
            from b in db.ClassBatches
            join co in db.ClassOfferings on b.ClassOfferingId equals co.Id
            where b.Id == batchId && co.TeacherProfileId == teacher.Id
            select b
        ).FirstOrDefaultAsync(ct);

        if (batch is null)
        {
            return NotFoundProblem("Batch not found.");
        }

        if (batch.Status is not (BatchStatus.Scheduled or BatchStatus.Ongoing))
        {
            return ConflictProblem("Live sessions can only be scheduled for Scheduled or Ongoing batches.");
        }

        if (!FallsWithinBatchDates(request.ScheduledStartAtUtc, request.ScheduledEndAtUtc, batch.StartsOn, batch.EndsOn))
        {
            return BadRequestProblem("Session dates (in Asia/Colombo) must fall within the batch start and end dates.");
        }

        var hasConflict = await HasOverlappingSessionAsync(
            teacher.Id,
            batch.Id,
            excludeSessionId: null,
            request.ScheduledStartAtUtc,
            request.ScheduledEndAtUtc,
            ct);

        if (hasConflict)
        {
            return ConflictProblem("Another non-cancelled live session for this batch or teacher overlaps with the requested time.");
        }

        var sessionId = Guid.NewGuid();
        var session = new LiveSession
        {
            Id = sessionId,
            BatchId = batch.Id,
            Title = title,
            Description = description,
            ScheduledStartAtUtc = request.ScheduledStartAtUtc.ToUniversalTime(),
            ScheduledEndAtUtc = request.ScheduledEndAtUtc.ToUniversalTime(),
            ProviderName = "LiveKit",
            ProviderSessionId = GetDeterministicRoomName(sessionId),
            Status = LiveSessionStatus.Scheduled,
            CreatedAtUtc = nowUtc
        };

        db.LiveSessions.Add(session);
        db.LiveSessionChangeLogs.Add(new LiveSessionChangeLog
        {
            Id = Guid.NewGuid(),
            LiveSessionId = session.Id,
            ActorUserId = userId,
            ChangeType = "Scheduled",
            NewStartAtUtc = session.ScheduledStartAtUtc,
            NewEndAtUtc = session.ScheduledEndAtUtc,
            CreatedAtUtc = nowUtc
        });

        await NotifyEnrolledStudentsAsync(
            batch.Id,
            "LiveSessionScheduled",
            $"New Live Class: {session.Title}",
            $"A live class '{session.Title}' has been scheduled for {FormatColombo(session.ScheduledStartAtUtc)}.",
            session.Id,
            nowUtc,
            ct);

        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);

        return Results.Created($"/api/v1/batches/{batch.Id}/sessions", ToResponse(session, nowUtc));
    }

    public async Task<IResult> ListBatchSessionsAsync(
        Guid batchId,
        ClaimsPrincipal principal,
        int? page,
        int? pageSize,
        string? status,
        CancellationToken ct)
    {
        if (!TryGetUserId(principal, out var userId))
        {
            return UnauthorizedProblem();
        }

        var p = page ?? 1;
        var ps = pageSize ?? 20;
        if (p < 1 || ps < 1 || ps > 100)
        {
            return BadRequestProblem("page must be >= 1 and pageSize must be between 1 and 100.");
        }

        LiveSessionStatus? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<LiveSessionStatus>(status.Trim(), ignoreCase: true, out var s))
            {
                return BadRequestProblem("Invalid status filter. Allowed values: Scheduled, Active, Completed, Cancelled.");
            }
            parsedStatus = s;
        }

        var nowUtc = clock.UtcNow;
        var isAuthorized = await IsBatchTeacherOrEntitledStudentAsync(batchId, userId, nowUtc, ct);
        if (!isAuthorized)
        {
            return NotFoundProblem("Batch not found.");
        }

        var query = db.LiveSessions
            .AsNoTracking()
            .Where(s => s.BatchId == batchId);

        if (parsedStatus.HasValue)
        {
            query = query.Where(s => s.Status == parsedStatus.Value);
        }

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderBy(s => s.ScheduledStartAtUtc)
            .ThenBy(s => s.Id)
            .Skip((p - 1) * ps)
            .Take(ps)
            .ToListAsync(ct);

        var responses = items.Select(s => ToResponse(s, nowUtc)).ToList();
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)ps);

        return Results.Ok(new LiveSessionPagedResult<LiveSessionResponse>(responses, p, ps, totalCount, totalPages));
    }

    public async Task<IResult> UpdateSessionAsync(
        Guid sessionId,
        ClaimsPrincipal principal,
        UpdateLiveSessionRequest request,
        CancellationToken ct)
    {
        if (!TryGetUserId(principal, out var userId))
        {
            return UnauthorizedProblem();
        }

        var owned = await LoadOwnedSessionAsync(sessionId, userId, ct);
        if (owned is null)
        {
            return NotFoundProblem("Live session not found.");
        }

        var (session, batch, teacher) = owned.Value;
        if (session.Status is LiveSessionStatus.Completed or LiveSessionStatus.Cancelled)
        {
            return ConflictProblem($"Cannot update a session in {session.Status} status.");
        }

        var timesChanged = request.ScheduledStartAtUtc.HasValue || request.ScheduledEndAtUtc.HasValue;
        if (timesChanged && session.Status == LiveSessionStatus.Active)
        {
            return ConflictProblem("Active sessions cannot be rescheduled.");
        }

        var newTitle = request.Title is not null ? request.Title.Trim() : session.Title;
        var newDescription = request.Description is not null ? request.Description.Trim() : session.Description;
        var newStart = request.ScheduledStartAtUtc?.ToUniversalTime() ?? session.ScheduledStartAtUtc;
        var newEnd = request.ScheduledEndAtUtc?.ToUniversalTime() ?? session.ScheduledEndAtUtc;
        var reason = request.Reason?.Trim();

        if (newTitle.Length is < 3 or > 200)
        {
            return BadRequestProblem("Title must be between 3 and 200 characters.");
        }
        if (newDescription.Length > 1000)
        {
            return BadRequestProblem("Description cannot exceed 1000 characters.");
        }
        if (reason?.Length > 500)
        {
            return BadRequestProblem("Reason cannot exceed 500 characters.");
        }
        if (timesChanged && string.IsNullOrWhiteSpace(reason))
        {
            return BadRequestProblem("A reason is required when rescheduling a session.");
        }

        var nowUtc = clock.UtcNow;
        if (timesChanged)
        {
            if (!ValidateSessionWindow(newStart, newEnd, nowUtc, out var timeError))
            {
                return BadRequestProblem(timeError!);
            }

            if (!FallsWithinBatchDates(newStart, newEnd, batch.StartsOn, batch.EndsOn))
            {
                return BadRequestProblem("Session dates (in Asia/Colombo) must fall within the batch start and end dates.");
            }

            var hasConflict = await HasOverlappingSessionAsync(
                teacher.Id,
                batch.Id,
                excludeSessionId: session.Id,
                newStart,
                newEnd,
                ct);

            if (hasConflict)
            {
                return ConflictProblem("Another non-cancelled live session for this batch or teacher overlaps with the requested time.");
            }
        }

        var prevStart = session.ScheduledStartAtUtc;
        var prevEnd = session.ScheduledEndAtUtc;

        session.Title = newTitle;
        session.Description = newDescription;
        session.ScheduledStartAtUtc = newStart;
        session.ScheduledEndAtUtc = newEnd;
        session.UpdatedAtUtc = nowUtc;

        db.LiveSessionChangeLogs.Add(new LiveSessionChangeLog
        {
            Id = Guid.NewGuid(),
            LiveSessionId = session.Id,
            ActorUserId = userId,
            ChangeType = timesChanged ? "Rescheduled" : "Updated",
            Reason = reason,
            PreviousStartAtUtc = prevStart,
            PreviousEndAtUtc = prevEnd,
            NewStartAtUtc = newStart,
            NewEndAtUtc = newEnd,
            CreatedAtUtc = nowUtc
        });

        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = userId,
            ActionType = timesChanged ? "LiveSessionRescheduled" : "LiveSessionUpdated",
            EntityType = "LiveSession",
            EntityId = session.Id.ToString(),
            Description = $"Live session '{session.Title}' updated. Reason: {reason ?? "None"}",
            CreatedAtUtc = nowUtc
        });

        if (timesChanged)
        {
            await NotifyEnrolledStudentsAsync(
                batch.Id,
                "LiveSessionRescheduled",
                $"Live Class Rescheduled: {session.Title}",
                $"The live class '{session.Title}' has been moved to {FormatColombo(session.ScheduledStartAtUtc)}. Reason: {reason}",
                session.Id,
                nowUtc,
                ct);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ConflictProblem("The session was modified concurrently. Please refresh and try again.");
        }

        return Results.Ok(ToResponse(session, nowUtc));
    }

    public async Task<IResult> CancelSessionAsync(
        Guid sessionId,
        ClaimsPrincipal principal,
        CancelLiveSessionRequest request,
        CancellationToken ct)
    {
        if (!TryGetUserId(principal, out var userId))
        {
            return UnauthorizedProblem();
        }

        var reason = request.Reason?.Trim() ?? string.Empty;
        if (reason.Length is < 3 or > 500)
        {
            return BadRequestProblem("Cancellation reason must be between 3 and 500 characters.");
        }

        var owned = await LoadOwnedSessionAsync(sessionId, userId, ct);
        if (owned is null)
        {
            return NotFoundProblem("Live session not found.");
        }

        var (session, batch, _) = owned.Value;
        if (session.Status == LiveSessionStatus.Cancelled)
        {
            return ConflictProblem("Session is already cancelled.");
        }
        if (session.Status == LiveSessionStatus.Completed)
        {
            return ConflictProblem("Completed sessions cannot be cancelled.");
        }

        var roomName = session.ProviderSessionId ?? GetDeterministicRoomName(session.Id);
        if (session.Status == LiveSessionStatus.Active)
        {
            if (!liveProvider.IsAvailable)
            {
                return ServiceUnavailableProblem("Live video provider is not configured.");
            }
            try
            {
                await liveProvider.DeleteRoomAsync(roomName, ct);
            }
            catch (LiveProviderException ex)
            {
                return ProviderProblem(ex);
            }
        }
        else if (liveProvider.IsAvailable)
        {
            try
            {
                await liveProvider.DeleteRoomAsync(roomName, ct);
            }
            catch (LiveProviderException ex)
            {
                logger.LogWarning(ex, "Best-effort room cleanup failed while cancelling scheduled session {SessionId}.", session.Id);
            }
        }

        var nowUtc = clock.UtcNow;
        session.Status = LiveSessionStatus.Cancelled;
        session.CancelledAtUtc = nowUtc;
        session.CancellationReason = reason;
        session.ActualEndAtUtc ??= session.ActualStartAtUtc.HasValue ? nowUtc : null;
        session.UpdatedAtUtc = nowUtc;

        await CloseOpenAttendanceIntervalsAsync(session.Id, nowUtc, "SessionCancelled", isReconciled: true, ct);

        db.LiveSessionChangeLogs.Add(new LiveSessionChangeLog
        {
            Id = Guid.NewGuid(),
            LiveSessionId = session.Id,
            ActorUserId = userId,
            ChangeType = "Cancelled",
            Reason = reason,
            PreviousStartAtUtc = session.ScheduledStartAtUtc,
            PreviousEndAtUtc = session.ScheduledEndAtUtc,
            CreatedAtUtc = nowUtc
        });

        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = userId,
            ActionType = "LiveSessionCancelled",
            EntityType = "LiveSession",
            EntityId = session.Id.ToString(),
            Description = $"Live session '{session.Title}' cancelled. Reason: {reason}",
            CreatedAtUtc = nowUtc
        });

        await NotifyEnrolledStudentsAsync(
            batch.Id,
            "LiveSessionCancelled",
            $"Live Class Cancelled: {session.Title}",
            $"The live class '{session.Title}' scheduled for {FormatColombo(session.ScheduledStartAtUtc)} has been cancelled. Reason: {reason}",
            session.Id,
            nowUtc,
            ct);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ConflictProblem("The session was modified concurrently. Please refresh and try again.");
        }

        return Results.Ok(ToResponse(session, nowUtc));
    }

    public async Task<IResult> EndSessionAsync(
        Guid sessionId,
        ClaimsPrincipal principal,
        CancellationToken ct)
    {
        if (!TryGetUserId(principal, out var userId))
        {
            return UnauthorizedProblem();
        }

        var owned = await LoadOwnedSessionAsync(sessionId, userId, ct);
        if (owned is null)
        {
            return NotFoundProblem("Live session not found.");
        }

        var (session, _, _) = owned.Value;
        if (session.Status != LiveSessionStatus.Active)
        {
            return ConflictProblem("Only Active sessions can be ended.");
        }

        var roomName = session.ProviderSessionId ?? GetDeterministicRoomName(session.Id);
        if (!liveProvider.IsAvailable)
        {
            return ServiceUnavailableProblem("Live video provider is not configured.");
        }
        try
        {
            await liveProvider.DeleteRoomAsync(roomName, ct);
        }
        catch (LiveProviderException ex)
        {
            return ProviderProblem(ex);
        }

        var nowUtc = clock.UtcNow;
        session.Status = LiveSessionStatus.Completed;
        session.ActualEndAtUtc ??= nowUtc;
        session.UpdatedAtUtc = nowUtc;

        await CloseOpenAttendanceIntervalsAsync(session.Id, nowUtc, "SessionEnded", isReconciled: true, ct);

        db.LiveSessionChangeLogs.Add(new LiveSessionChangeLog
        {
            Id = Guid.NewGuid(),
            LiveSessionId = session.Id,
            ActorUserId = userId,
            ChangeType = "Completed",
            CreatedAtUtc = nowUtc
        });

        await db.SaveChangesAsync(ct);
        return Results.Ok(ToResponse(session, nowUtc));
    }

    public async Task<IResult> JoinSessionAsync(
        Guid sessionId,
        ClaimsPrincipal principal,
        CancellationToken ct)
    {
        if (!TryGetUserId(principal, out var userId))
        {
            return UnauthorizedProblem();
        }

        var user = await db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId, ct);

        if (user is null || !user.IsActive || user.SuspendedAtUtc is not null || !user.EmailConfirmed)
        {
            return UnauthorizedProblem();
        }

        var session = await db.LiveSessions.FirstOrDefaultAsync(s => s.Id == sessionId, ct);
        if (session is null)
        {
            return NotFoundProblem("Live session not found.");
        }

        var batch = await db.ClassBatches
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == session.BatchId, ct);
        if (batch is null)
        {
            return NotFoundProblem("Live session not found.");
        }

        var nowUtc = clock.UtcNow;
        var teacher = await (
            from co in db.ClassOfferings.AsNoTracking()
            join tp in db.TeacherProfiles.AsNoTracking() on co.TeacherProfileId equals tp.Id
            where co.Id == batch.ClassOfferingId && tp.UserId == userId && tp.VerificationStatus == VerificationStatus.Approved
            select tp
        ).FirstOrDefaultAsync(ct);

        string role;
        string participantIdentity;
        string[] publishSources;

        if (teacher is not null)
        {
            role = "Teacher";
            participantIdentity = GetTeacherIdentity(teacher.Id);
            publishSources = TeacherPublishSources;
        }
        else
        {
            var student = await db.StudentProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(sp => sp.UserId == userId, ct);

            if (student is null)
            {
                return NotFoundProblem("Live session not found.");
            }

            var hasActiveEntitlement = await db.Enrollments
                .AsNoTracking()
                .AnyAsync(e => e.BatchId == batch.Id
                            && e.StudentId == student.Id
                            && e.Status == EnrollmentStatus.Active
                            && e.AccessStartsAtUtc <= nowUtc
                            && (e.AccessEndsAtUtc == null || e.AccessEndsAtUtc >= nowUtc), ct);

            if (!hasActiveEntitlement)
            {
                return NotFoundProblem("Live session not found.");
            }

            var participantState = await db.LiveSessionParticipantStates
                .AsNoTracking()
                .FirstOrDefaultAsync(ps => ps.LiveSessionId == session.Id && ps.UserId == userId, ct);

            if (participantState is { IsRemoved: true })
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status403Forbidden,
                    title: "Forbidden",
                    detail: "You have been removed from this live session.");
            }

            role = "Student";
            participantIdentity = GetStudentIdentity(student.Id);
            publishSources = participantState is { CanScreenShare: true }
                ? StudentScreenSharePublishSources
                : StudentDefaultPublishSources;
        }

        if (batch.Status is not (BatchStatus.Scheduled or BatchStatus.Ongoing))
        {
            return ConflictProblem("This batch is not active for live sessions.");
        }

        if (session.Status is LiveSessionStatus.Cancelled or LiveSessionStatus.Completed)
        {
            return ConflictProblem($"This session is {session.Status} and cannot be joined.");
        }

        if (!IsWithinJoinWindow(session, nowUtc))
        {
            return ConflictProblem("The join window for this live session is not currently open.");
        }

        if (!liveProvider.IsAvailable)
        {
            return ServiceUnavailableProblem("Live video provider is not configured.");
        }

        var roomName = session.ProviderSessionId ?? GetDeterministicRoomName(session.Id);
        try
        {
            await liveProvider.EnsureRoomAsync(roomName, TimeSpan.FromMinutes(15), ct);
        }
        catch (LiveProviderException ex)
        {
            return ProviderProblem(ex);
        }

        if (session.Status == LiveSessionStatus.Scheduled && role == "Teacher")
        {
            session.Status = LiveSessionStatus.Active;
            session.ActualStartAtUtc ??= nowUtc;
            session.ProviderSessionId ??= roomName;
            session.UpdatedAtUtc = nowUtc;

            db.LiveSessionChangeLogs.Add(new LiveSessionChangeLog
            {
                Id = Guid.NewGuid(),
                LiveSessionId = session.Id,
                ActorUserId = userId,
                ChangeType = "Started",
                CreatedAtUtc = nowUtc
            });

            await db.SaveChangesAsync(ct);
        }

        var tokenResult = liveProvider.CreateJoinToken(new LiveJoinTokenRequest(
            RoomName: roomName,
            ParticipantIdentity: participantIdentity,
            ParticipantRoleLabel: role,
            CanPublish: true,
            CanSubscribe: true,
            CanPublishSources: publishSources,
            ParticipantName: user.FullName));

        return Results.Ok(new JoinLiveSessionResponse(
            ProviderName: "LiveKit",
            Url: liveProvider.ClientUrl,
            Token: tokenResult.Token,
            ExpiresAtUtc: tokenResult.ExpiresAtUtc,
            RoomName: roomName,
            SessionId: session.Id,
            Role: role,
            ParticipantIdentity: participantIdentity,
            CanPublishSources: publishSources));
    }

    public async Task<IResult> HandleProviderWebhookAsync(HttpContext httpContext, CancellationToken ct)
    {
        if (!liveProvider.IsAvailable)
        {
            return ServiceUnavailableProblem("Live video provider is not configured.");
        }

        var contentType = httpContext.Request.ContentType;
        if (string.IsNullOrWhiteSpace(contentType) ||
            (!contentType.Contains("application/json", StringComparison.OrdinalIgnoreCase) &&
             !contentType.Contains("application/webhook+json", StringComparison.OrdinalIgnoreCase)))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status415UnsupportedMediaType,
                title: "Unsupported Media Type",
                detail: "Content-Type must be application/json or application/webhook+json.");
        }

        var maxBytes = Math.Max(1024, _options.MaxWebhookBodyBytes);
        if (httpContext.Request.ContentLength.HasValue && httpContext.Request.ContentLength.Value > maxBytes)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status413PayloadTooLarge,
                title: "Payload Too Large",
                detail: "Webhook payload exceeds the maximum allowed size.");
        }

        using var ms = new MemoryStream();
        var buffer = new byte[8192];
        int totalRead = 0;
        int read;
        while ((read = await httpContext.Request.Body.ReadAsync(buffer, ct)) > 0)
        {
            totalRead += read;
            if (totalRead > maxBytes)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status413PayloadTooLarge,
                    title: "Payload Too Large",
                    detail: "Webhook payload exceeds the maximum allowed size.");
            }
            ms.Write(buffer, 0, read);
        }

        var rawBody = Encoding.UTF8.GetString(ms.ToArray());
        var authHeader = httpContext.Request.Headers.Authorization.ToString();

        var verification = liveProvider.VerifyAndParseWebhook(rawBody, authHeader);
        if (!verification.IsValid || verification.Payload is null)
        {
            logger.LogWarning("Rejected LiveKit webhook: {Reason}", verification.Error);
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: "Invalid webhook signature.");
        }

        var payload = verification.Payload;
        var nowUtc = clock.UtcNow;
        var eventTime = payload.CreatedAtUtc ?? nowUtc;

        var existingEvent = await db.LiveWebhookEvents
            .AsNoTracking()
            .AnyAsync(e => e.ProviderEventId == payload.EventId, ct);

        if (existingEvent)
        {
            return Results.Ok(new { status = "duplicate" });
        }

        LiveSession? session = null;
        if (!string.IsNullOrWhiteSpace(payload.RoomName))
        {
            session = await db.LiveSessions.FirstOrDefaultAsync(
                s => s.ProviderSessionId == payload.RoomName, ct);
        }

        var outcome = "Ignored";
        if (session is not null)
        {
            outcome = await ProcessSessionWebhookEventAsync(session, payload, eventTime, ct);
        }

        db.LiveWebhookEvents.Add(new LiveWebhookEvent
        {
            Id = Guid.NewGuid(),
            ProviderEventId = payload.EventId,
            EventType = payload.EventType,
            RoomName = payload.RoomName,
            ParticipantIdentity = payload.ParticipantIdentity,
            LiveSessionId = session?.Id,
            Outcome = outcome,
            ReceivedAtUtc = nowUtc,
            EventCreatedAtUtc = payload.CreatedAtUtc
        });

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Unique constraint on ProviderEventId protects against concurrent duplicate delivery
            return Results.Ok(new { status = "duplicate" });
        }

        return Results.Ok(new { status = outcome.ToLowerInvariant() });
    }

    public async Task<IResult> GetSessionAttendanceAsync(
        Guid sessionId,
        ClaimsPrincipal principal,
        int? page,
        int? pageSize,
        CancellationToken ct)
    {
        if (!TryGetUserId(principal, out var userId))
        {
            return UnauthorizedProblem();
        }

        var p = page ?? 1;
        var ps = pageSize ?? 50;
        if (p < 1 || ps < 1 || ps > 100)
        {
            return BadRequestProblem("page must be >= 1 and pageSize must be between 1 and 100.");
        }

        var owned = await LoadOwnedSessionAsync(sessionId, userId, ct);
        if (owned is null)
        {
            return NotFoundProblem("Live session not found.");
        }

        var (session, _, _) = owned.Value;
        var nowUtc = clock.UtcNow;

        // Reconcile stale open intervals if the session has already ended or its join window has closed
        var windowEnd = session.ScheduledEndAtUtc.AddMinutes(Math.Max(0, _options.JoinAfterEndMinutes));
        if (session.Status is LiveSessionStatus.Completed or LiveSessionStatus.Cancelled || nowUtc > windowEnd)
        {
            var reconcileAt = session.ActualEndAtUtc ?? session.CancelledAtUtc ?? session.ScheduledEndAtUtc;
            var reconciled = await CloseOpenAttendanceIntervalsAsync(
                session.Id, reconcileAt, "SessionEndedReconciled", isReconciled: true, ct);
            if (reconciled > 0)
            {
                await db.SaveChangesAsync(ct);
            }
        }

        var attendances = await (
            from a in db.LiveAttendances.AsNoTracking()
            join sp in db.StudentProfiles.AsNoTracking() on a.StudentId equals sp.Id
            join u in db.Users.AsNoTracking() on sp.UserId equals u.Id
            where a.LiveSessionId == sessionId
            orderby a.JoinedAtUtc, a.Id
            select new
            {
                a.Id,
                a.StudentId,
                StudentName = u.FullName,
                a.JoinedAtUtc,
                a.LeftAtUtc,
                a.DurationSeconds,
                a.ClosedReason,
                a.IsReconciled
            }
        ).ToListAsync(ct);

        var grouped = attendances
            .GroupBy(a => new { a.StudentId, a.StudentName })
            .OrderBy(g => g.Key.StudentName)
            .ThenBy(g => g.Key.StudentId)
            .ToList();

        var totalCount = grouped.Count;
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)ps);

        var pageItems = grouped
            .Skip((p - 1) * ps)
            .Take(ps)
            .Select(g =>
            {
                var intervals = g.Select(x => new LiveAttendanceIntervalDto(
                    x.Id,
                    x.JoinedAtUtc,
                    x.LeftAtUtc,
                    x.DurationSeconds ?? (x.LeftAtUtc.HasValue
                        ? (int)Math.Max(0, (x.LeftAtUtc.Value - x.JoinedAtUtc).TotalSeconds)
                        : (int)Math.Max(0, (nowUtc - x.JoinedAtUtc).TotalSeconds)),
                    x.ClosedReason,
                    x.IsReconciled)).ToList();

                var mergedTotalSeconds = ComputeMergedDurationSeconds(
                    g.Select(x => (x.JoinedAtUtc, x.LeftAtUtc ?? nowUtc)));

                return new StudentLiveAttendanceSummaryDto(
                    g.Key.StudentId,
                    g.Key.StudentName,
                    mergedTotalSeconds,
                    intervals);
            })
            .ToList();

        return Results.Ok(new LiveSessionPagedResult<StudentLiveAttendanceSummaryDto>(
            pageItems, p, ps, totalCount, totalPages));
    }

    public async Task<IResult> SetParticipantScreenShareAsync(
        Guid sessionId,
        Guid studentId,
        ClaimsPrincipal principal,
        SetParticipantScreenShareRequest request,
        CancellationToken ct)
    {
        if (!TryGetUserId(principal, out var userId))
        {
            return UnauthorizedProblem();
        }

        var owned = await LoadOwnedSessionAsync(sessionId, userId, ct);
        if (owned is null)
        {
            return NotFoundProblem("Live session not found.");
        }

        var (session, batch, _) = owned.Value;
        if (session.Status is LiveSessionStatus.Completed or LiveSessionStatus.Cancelled)
        {
            return ConflictProblem($"Cannot update participant permissions for a {session.Status} session.");
        }

        var student = await (
            from e in db.Enrollments.AsNoTracking()
            join sp in db.StudentProfiles.AsNoTracking() on e.StudentId equals sp.Id
            where e.BatchId == batch.Id && sp.Id == studentId && e.Status == EnrollmentStatus.Active
            select sp
        ).FirstOrDefaultAsync(ct);

        if (student is null)
        {
            return NotFoundProblem("Enrolled student not found in this session's batch.");
        }

        var nowUtc = clock.UtcNow;
        var state = await db.LiveSessionParticipantStates
            .FirstOrDefaultAsync(ps => ps.LiveSessionId == session.Id && ps.UserId == student.UserId, ct);

        if (state is { IsRemoved: true })
        {
            return ConflictProblem("Cannot grant screen share to a removed participant.");
        }

        if (session.Status == LiveSessionStatus.Active)
        {
            if (!liveProvider.IsAvailable)
            {
                return ServiceUnavailableProblem("Live video provider is not configured.");
            }
            var roomName = session.ProviderSessionId ?? GetDeterministicRoomName(session.Id);
            var sources = request.CanScreenShare ? StudentScreenSharePublishSources : StudentDefaultPublishSources;
            try
            {
                await liveProvider.UpdateParticipantPermissionsAsync(
                    roomName,
                    GetStudentIdentity(student.Id),
                    canPublish: true,
                    canSubscribe: true,
                    sources,
                    ct);
            }
            catch (LiveProviderException ex)
            {
                return ProviderProblem(ex);
            }
        }

        if (state is null)
        {
            state = new LiveSessionParticipantState
            {
                Id = Guid.NewGuid(),
                LiveSessionId = session.Id,
                UserId = student.UserId,
                Role = "Student",
                CanScreenShare = request.CanScreenShare,
                IsRemoved = false,
                UpdatedAtUtc = nowUtc,
                UpdatedByUserId = userId
            };
            db.LiveSessionParticipantStates.Add(state);
        }
        else
        {
            state.CanScreenShare = request.CanScreenShare;
            state.UpdatedAtUtc = nowUtc;
            state.UpdatedByUserId = userId;
        }

        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = userId,
            ActionType = "LiveParticipantScreenShareUpdated",
            EntityType = "LiveSession",
            EntityId = session.Id.ToString(),
            Description = $"Student {student.Id} screen share set to {request.CanScreenShare}.",
            CreatedAtUtc = nowUtc
        });

        await db.SaveChangesAsync(ct);

        return Results.Ok(new LiveSessionParticipantStateResponse(
            session.Id, student.Id, state.CanScreenShare, state.IsRemoved, state.UpdatedAtUtc));
    }

    public async Task<IResult> MuteParticipantTrackAsync(
        Guid sessionId,
        Guid studentId,
        ClaimsPrincipal principal,
        MuteParticipantTrackRequest request,
        CancellationToken ct)
    {
        if (!TryGetUserId(principal, out var userId))
        {
            return UnauthorizedProblem();
        }

        var owned = await LoadOwnedSessionAsync(sessionId, userId, ct);
        if (owned is null)
        {
            return NotFoundProblem("Live session not found.");
        }

        var (session, batch, _) = owned.Value;
        if (session.Status != LiveSessionStatus.Active)
        {
            return ConflictProblem("Participants can only be muted in an Active session.");
        }

        var studentExists = await db.Enrollments
            .AsNoTracking()
            .AnyAsync(e => e.BatchId == batch.Id && e.StudentId == studentId && e.Status == EnrollmentStatus.Active, ct);
        if (!studentExists)
        {
            return NotFoundProblem("Enrolled student not found in this session's batch.");
        }

        if (!liveProvider.IsAvailable)
        {
            return ServiceUnavailableProblem("Live video provider is not configured.");
        }

        var roomName = session.ProviderSessionId ?? GetDeterministicRoomName(session.Id);
        var identity = GetStudentIdentity(studentId);
        var trackSid = request.TrackSid?.Trim();

        try
        {
            if (string.IsNullOrWhiteSpace(trackSid))
            {
                var targetSource = string.IsNullOrWhiteSpace(request.Source) ? "microphone" : request.Source.Trim();
                var participants = await liveProvider.ListParticipantsAsync(roomName, ct);
                var participant = participants.FirstOrDefault(p => p.Identity == identity);
                var track = participant?.Tracks.FirstOrDefault(t =>
                    t.Source.Contains(targetSource, StringComparison.OrdinalIgnoreCase));

                if (track is null || string.IsNullOrWhiteSpace(track.Sid))
                {
                    return NotFoundProblem("Active matching published track not found for this participant.");
                }
                trackSid = track.Sid;
            }

            await liveProvider.MutePublishedTrackAsync(roomName, identity, trackSid, request.Muted, ct);
        }
        catch (LiveProviderException ex)
        {
            return ProviderProblem(ex);
        }

        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = userId,
            ActionType = "LiveParticipantMuted",
            EntityType = "LiveSession",
            EntityId = session.Id.ToString(),
            Description = $"Student {studentId} track {trackSid} muted={request.Muted}.",
            CreatedAtUtc = clock.UtcNow
        });

        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    public async Task<IResult> RemoveParticipantAsync(
        Guid sessionId,
        Guid studentId,
        ClaimsPrincipal principal,
        RemoveParticipantRequest request,
        CancellationToken ct)
    {
        if (!TryGetUserId(principal, out var userId))
        {
            return UnauthorizedProblem();
        }

        var owned = await LoadOwnedSessionAsync(sessionId, userId, ct);
        if (owned is null)
        {
            return NotFoundProblem("Live session not found.");
        }

        var (session, batch, _) = owned.Value;
        if (session.Status is LiveSessionStatus.Completed or LiveSessionStatus.Cancelled)
        {
            return ConflictProblem($"Cannot remove a participant from a {session.Status} session.");
        }

        var student = await (
            from e in db.Enrollments.AsNoTracking()
            join sp in db.StudentProfiles.AsNoTracking() on e.StudentId equals sp.Id
            where e.BatchId == batch.Id && sp.Id == studentId && e.Status == EnrollmentStatus.Active
            select sp
        ).FirstOrDefaultAsync(ct);

        if (student is null)
        {
            return NotFoundProblem("Enrolled student not found in this session's batch.");
        }

        var reason = request.Reason?.Trim();
        if (reason?.Length > 500)
        {
            return BadRequestProblem("Reason cannot exceed 500 characters.");
        }

        if (session.Status == LiveSessionStatus.Active)
        {
            if (!liveProvider.IsAvailable)
            {
                return ServiceUnavailableProblem("Live video provider is not configured.");
            }
            var roomName = session.ProviderSessionId ?? GetDeterministicRoomName(session.Id);
            try
            {
                await liveProvider.RemoveParticipantAsync(roomName, GetStudentIdentity(student.Id), ct);
            }
            catch (LiveProviderException ex)
            {
                return ProviderProblem(ex);
            }
        }

        var nowUtc = clock.UtcNow;
        var state = await db.LiveSessionParticipantStates
            .FirstOrDefaultAsync(ps => ps.LiveSessionId == session.Id && ps.UserId == student.UserId, ct);

        if (state is null)
        {
            state = new LiveSessionParticipantState
            {
                Id = Guid.NewGuid(),
                LiveSessionId = session.Id,
                UserId = student.UserId,
                Role = "Student",
                CanScreenShare = false,
                IsRemoved = true,
                RemovedAtUtc = nowUtc,
                RemovedReason = reason,
                UpdatedAtUtc = nowUtc,
                UpdatedByUserId = userId
            };
            db.LiveSessionParticipantStates.Add(state);
        }
        else
        {
            state.CanScreenShare = false;
            state.IsRemoved = true;
            state.RemovedAtUtc = nowUtc;
            state.RemovedReason = reason;
            state.UpdatedAtUtc = nowUtc;
            state.UpdatedByUserId = userId;
        }

        var openIntervals = await db.LiveAttendances
            .Where(a => a.LiveSessionId == session.Id && a.StudentId == student.Id && a.LeftAtUtc == null)
            .ToListAsync(ct);

        foreach (var interval in openIntervals)
        {
            var leftAt = nowUtc >= interval.JoinedAtUtc ? nowUtc : interval.JoinedAtUtc;
            interval.LeftAtUtc = leftAt;
            interval.DurationSeconds = (int)Math.Max(0, (leftAt - interval.JoinedAtUtc).TotalSeconds);
            interval.ClosedReason = "ParticipantRemoved";
        }

        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = userId,
            ActionType = "LiveParticipantRemoved",
            EntityType = "LiveSession",
            EntityId = session.Id.ToString(),
            Description = $"Student {student.Id} removed from session. Reason: {reason ?? "None"}",
            CreatedAtUtc = nowUtc
        });

        await db.SaveChangesAsync(ct);

        return Results.Ok(new LiveSessionParticipantStateResponse(
            session.Id, student.Id, state.CanScreenShare, state.IsRemoved, state.UpdatedAtUtc));
    }

    private async Task<string> ProcessSessionWebhookEventAsync(
        LiveSession session,
        LiveWebhookEventPayload payload,
        DateTimeOffset eventTime,
        CancellationToken ct)
    {
        switch (payload.EventType)
        {
            case "room_started":
                if (session.Status == LiveSessionStatus.Scheduled)
                {
                    session.Status = LiveSessionStatus.Active;
                    session.ActualStartAtUtc ??= eventTime;
                    session.UpdatedAtUtc = eventTime;
                }
                return "Processed";

            case "room_finished":
                if (session.Status == LiveSessionStatus.Active)
                {
                    session.Status = LiveSessionStatus.Completed;
                    session.ActualEndAtUtc ??= eventTime;
                    session.UpdatedAtUtc = eventTime;
                }
                await CloseOpenAttendanceIntervalsAsync(session.Id, eventTime, "SessionEndedReconciled", isReconciled: true, ct);
                return "Processed";

            case "participant_joined":
                if (session.Status == LiveSessionStatus.Scheduled)
                {
                    session.Status = LiveSessionStatus.Active;
                    session.ActualStartAtUtc ??= eventTime;
                    session.UpdatedAtUtc = eventTime;
                }

                if (!TryParseStudentIdentity(payload.ParticipantIdentity, out var joinedStudentId))
                {
                    return "Processed";
                }

                var studentExists = await db.StudentProfiles.AsNoTracking().AnyAsync(s => s.Id == joinedStudentId, ct);
                if (!studentExists)
                {
                    return "Ignored";
                }

                var existingOpen = await db.LiveAttendances
                    .Where(a => a.LiveSessionId == session.Id && a.StudentId == joinedStudentId && a.LeftAtUtc == null)
                    .OrderByDescending(a => a.JoinedAtUtc)
                    .FirstOrDefaultAsync(ct);

                if (existingOpen is not null)
                {
                    var closeAt = eventTime >= existingOpen.JoinedAtUtc ? eventTime : existingOpen.JoinedAtUtc;
                    existingOpen.LeftAtUtc = closeAt;
                    existingOpen.DurationSeconds = (int)Math.Max(0, (closeAt - existingOpen.JoinedAtUtc).TotalSeconds);
                    existingOpen.ClosedReason = "ReconnectReconciled";
                    existingOpen.IsReconciled = true;
                }

                db.LiveAttendances.Add(new LiveAttendance
                {
                    Id = Guid.NewGuid(),
                    LiveSessionId = session.Id,
                    StudentId = joinedStudentId,
                    JoinedAtUtc = eventTime,
                    ProviderParticipantId = payload.ParticipantSid,
                    ProviderJoinEventId = payload.EventId
                });
                return "Processed";

            case "participant_left":
                if (!TryParseStudentIdentity(payload.ParticipantIdentity, out var leftStudentId))
                {
                    return "Processed";
                }

                var openInterval = await db.LiveAttendances
                    .Where(a => a.LiveSessionId == session.Id && a.StudentId == leftStudentId && a.LeftAtUtc == null)
                    .OrderByDescending(a => a.JoinedAtUtc)
                    .FirstOrDefaultAsync(ct);

                if (openInterval is null)
                {
                    return "Ignored";
                }

                var leftAt = eventTime >= openInterval.JoinedAtUtc ? eventTime : openInterval.JoinedAtUtc;
                openInterval.LeftAtUtc = leftAt;
                openInterval.DurationSeconds = (int)Math.Max(0, (leftAt - openInterval.JoinedAtUtc).TotalSeconds);
                openInterval.ProviderLeaveEventId = payload.EventId;
                openInterval.ClosedReason = "WebhookLeft";
                return "Processed";

            default:
                return "Ignored";
        }
    }

    private async Task<int> CloseOpenAttendanceIntervalsAsync(
        Guid sessionId,
        DateTimeOffset closedAtUtc,
        string reason,
        bool isReconciled,
        CancellationToken ct)
    {
        var openIntervals = await db.LiveAttendances
            .Where(a => a.LiveSessionId == sessionId && a.LeftAtUtc == null)
            .ToListAsync(ct);

        foreach (var interval in openIntervals)
        {
            var leftAt = closedAtUtc >= interval.JoinedAtUtc ? closedAtUtc : interval.JoinedAtUtc;
            interval.LeftAtUtc = leftAt;
            interval.DurationSeconds = (int)Math.Max(0, (leftAt - interval.JoinedAtUtc).TotalSeconds);
            interval.ClosedReason = reason;
            interval.IsReconciled = isReconciled;
        }

        return openIntervals.Count;
    }

    private async Task<(LiveSession Session, ClassBatch Batch, TeacherProfile Teacher)?> LoadOwnedSessionAsync(
        Guid sessionId,
        Guid userId,
        CancellationToken ct)
    {
        var result = await (
            from s in db.LiveSessions
            join b in db.ClassBatches on s.BatchId equals b.Id
            join co in db.ClassOfferings on b.ClassOfferingId equals co.Id
            join tp in db.TeacherProfiles on co.TeacherProfileId equals tp.Id
            where s.Id == sessionId
               && tp.UserId == userId
               && tp.VerificationStatus == VerificationStatus.Approved
            select new { s, b, tp }
        ).FirstOrDefaultAsync(ct);

        return result is null ? null : (result.s, result.b, result.tp);
    }

    private async Task<bool> IsBatchTeacherOrEntitledStudentAsync(
        Guid batchId,
        Guid userId,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        var isTeacher = await (
            from b in db.ClassBatches.AsNoTracking()
            join co in db.ClassOfferings.AsNoTracking() on b.ClassOfferingId equals co.Id
            join tp in db.TeacherProfiles.AsNoTracking() on co.TeacherProfileId equals tp.Id
            where b.Id == batchId && tp.UserId == userId && tp.VerificationStatus == VerificationStatus.Approved
            select b.Id
        ).AnyAsync(ct);

        if (isTeacher) return true;

        return await (
            from e in db.Enrollments.AsNoTracking()
            join sp in db.StudentProfiles.AsNoTracking() on e.StudentId equals sp.Id
            where e.BatchId == batchId
               && sp.UserId == userId
               && e.Status == EnrollmentStatus.Active
               && e.AccessStartsAtUtc <= nowUtc
               && (e.AccessEndsAtUtc == null || e.AccessEndsAtUtc >= nowUtc)
            select e.Id
        ).AnyAsync(ct);
    }

    private async Task<bool> HasOverlappingSessionAsync(
        Guid teacherProfileId,
        Guid batchId,
        Guid? excludeSessionId,
        DateTimeOffset startUtc,
        DateTimeOffset endUtc,
        CancellationToken ct)
    {
        var teacherBatchIds =
            from b in db.ClassBatches.AsNoTracking()
            join co in db.ClassOfferings.AsNoTracking() on b.ClassOfferingId equals co.Id
            where co.TeacherProfileId == teacherProfileId
            select b.Id;

        return await db.LiveSessions
            .AsNoTracking()
            .AnyAsync(s =>
                s.Status != LiveSessionStatus.Cancelled &&
                (!excludeSessionId.HasValue || s.Id != excludeSessionId.Value) &&
                (s.BatchId == batchId || teacherBatchIds.Contains(s.BatchId)) &&
                s.ScheduledStartAtUtc < endUtc &&
                (s.Status == LiveSessionStatus.Completed
                    ? s.ActualEndAtUtc ?? s.ScheduledEndAtUtc
                    : s.ScheduledEndAtUtc) > startUtc,
                ct);
    }

    private async Task NotifyEnrolledStudentsAsync(
        Guid batchId,
        string type,
        string title,
        string message,
        Guid sessionId,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        var studentUserIds = await (
            from e in db.Enrollments.AsNoTracking()
            join sp in db.StudentProfiles.AsNoTracking() on e.StudentId equals sp.Id
            where e.BatchId == batchId && (e.Status == EnrollmentStatus.Active || e.Status == EnrollmentStatus.Pending)
            select sp.UserId
        ).Distinct().ToListAsync(ct);

        foreach (var sUserId in studentUserIds)
        {
            db.Notifications.Add(new Notification
            {
                Id = Guid.NewGuid(),
                UserId = sUserId,
                Type = type,
                Title = title.Length > 200 ? title[..200] : title,
                Message = message.Length > 1000 ? message[..1000] : message,
                RelatedEntityType = "LiveSession",
                RelatedEntityId = sessionId,
                IsRead = false,
                CreatedAtUtc = nowUtc
            });
        }
    }

    private bool IsWithinJoinWindow(LiveSession session, DateTimeOffset nowUtc)
    {
        var openAt = session.ScheduledStartAtUtc.AddMinutes(-Math.Max(0, _options.JoinBeforeStartMinutes));
        var closeAt = session.ScheduledEndAtUtc.AddMinutes(Math.Max(0, _options.JoinAfterEndMinutes));
        return nowUtc >= openAt && nowUtc <= closeAt;
    }

    private LiveSessionResponse ToResponse(LiveSession session, DateTimeOffset nowUtc)
    {
        var canJoin = session.Status is LiveSessionStatus.Scheduled or LiveSessionStatus.Active
            && IsWithinJoinWindow(session, nowUtc);

        return new LiveSessionResponse(
            session.Id,
            session.BatchId,
            session.Title,
            session.Description,
            session.ScheduledStartAtUtc,
            session.ScheduledEndAtUtc,
            session.Status.ToString(),
            session.ActualStartAtUtc,
            session.ActualEndAtUtc,
            session.CancelledAtUtc,
            session.CancellationReason,
            canJoin,
            session.CreatedAtUtc,
            session.UpdatedAtUtc);
    }

    private static bool ValidateSessionWindow(
        DateTimeOffset startUtc,
        DateTimeOffset endUtc,
        DateTimeOffset nowUtc,
        out string? error)
    {
        error = null;
        if (endUtc <= startUtc)
        {
            error = "ScheduledEndAtUtc must be after ScheduledStartAtUtc.";
            return false;
        }

        var duration = endUtc - startUtc;
        if (duration < TimeSpan.FromMinutes(15) || duration > TimeSpan.FromHours(8))
        {
            error = "Session duration must be between 15 minutes and 8 hours.";
            return false;
        }

        if (startUtc < nowUtc.AddMinutes(-1))
        {
            error = "ScheduledStartAtUtc cannot be in the past.";
            return false;
        }

        return true;
    }

    private static bool FallsWithinBatchDates(
        DateTimeOffset startUtc,
        DateTimeOffset endUtc,
        DateOnly batchStartsOn,
        DateOnly batchEndsOn)
    {
        var startLocal = TimeZoneInfo.ConvertTime(startUtc, ColomboTimeZone);
        var endLocal = TimeZoneInfo.ConvertTime(endUtc, ColomboTimeZone);
        var startDate = DateOnly.FromDateTime(startLocal.DateTime);
        var endDate = DateOnly.FromDateTime(endLocal.DateTime);
        return startDate >= batchStartsOn && endDate <= batchEndsOn;
    }

    private static string FormatColombo(DateTimeOffset utc)
    {
        var local = TimeZoneInfo.ConvertTime(utc, ColomboTimeZone);
        return $"{local:yyyy-MM-dd HH:mm} (Asia/Colombo)";
    }

    private static int ComputeMergedDurationSeconds(IEnumerable<(DateTimeOffset Start, DateTimeOffset End)> intervals)
    {
        var sorted = intervals
            .Where(i => i.End > i.Start)
            .OrderBy(i => i.Start)
            .ThenBy(i => i.End)
            .ToList();

        if (sorted.Count == 0) return 0;

        double totalSeconds = 0;
        var currentStart = sorted[0].Start;
        var currentEnd = sorted[0].End;

        for (var i = 1; i < sorted.Count; i++)
        {
            if (sorted[i].Start <= currentEnd)
            {
                if (sorted[i].End > currentEnd)
                {
                    currentEnd = sorted[i].End;
                }
            }
            else
            {
                totalSeconds += (currentEnd - currentStart).TotalSeconds;
                currentStart = sorted[i].Start;
                currentEnd = sorted[i].End;
            }
        }

        totalSeconds += (currentEnd - currentStart).TotalSeconds;
        return (int)Math.Round(totalSeconds, MidpointRounding.AwayFromZero);
    }

    private static bool TryParseStudentIdentity(string? identity, out Guid studentId)
    {
        studentId = Guid.Empty;
        if (string.IsNullOrWhiteSpace(identity) || !identity.StartsWith("s_", StringComparison.Ordinal))
        {
            return false;
        }
        return Guid.TryParseExact(identity.AsSpan(2), "N", out studentId);
    }

    private static bool TryGetUserId(ClaimsPrincipal principal, out Guid userId)
    {
        var claim = principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(claim, out userId);
    }

    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction?> StartSerializableOrDefaultTxAsync(CancellationToken ct)
    {
        return db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
    }

    private static TimeZoneInfo ResolveColomboTimeZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Colombo"); }
        catch (TimeZoneNotFoundException)
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById("Sri Lanka Standard Time"); }
            catch (TimeZoneNotFoundException)
            {
                return TimeZoneInfo.CreateCustomTimeZone("Asia/Colombo", TimeSpan.FromHours(5.5), "Asia/Colombo", "Asia/Colombo");
            }
        }
    }

    private static IResult UnauthorizedProblem() => Results.Problem(
        statusCode: StatusCodes.Status401Unauthorized, title: "Unauthorized", detail: "Invalid or missing user identity.");

    private static IResult BadRequestProblem(string detail) => Results.Problem(
        statusCode: StatusCodes.Status400BadRequest, title: "Bad Request", detail: detail);

    private static IResult NotFoundProblem(string detail) => Results.Problem(
        statusCode: StatusCodes.Status404NotFound, title: "Not Found", detail: detail);

    private static IResult ConflictProblem(string detail) => Results.Problem(
        statusCode: StatusCodes.Status409Conflict, title: "Conflict", detail: detail);

    private static IResult ServiceUnavailableProblem(string detail) => Results.Problem(
        statusCode: StatusCodes.Status503ServiceUnavailable, title: "Service Unavailable", detail: detail);

    private static IResult ProviderProblem(LiveProviderException ex) => Results.Problem(
        statusCode: ex.StatusCode is 502 or 503 or 504 ? ex.StatusCode : StatusCodes.Status502BadGateway,
        title: "Live Video Provider Error",
        detail: ex.Message);
}
