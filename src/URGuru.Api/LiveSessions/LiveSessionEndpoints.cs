using System.Security.Claims;
using URGuru.BuildingBlocks.Security;

namespace URGuru.Api.LiveSessions;

public static class LiveSessionEndpoints
{
    public static IEndpointRouteBuilder MapLiveSessionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1").WithTags("LiveSessions");

        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            context.HttpContext.Response.Headers.Pragma = "no-cache";
            return await next(context);
        });

        // MVP-06-001 [LIVE01]
        group.MapPost("/teacher/batches/{batchId:guid}/sessions", (
            Guid batchId,
            ClaimsPrincipal principal,
            ScheduleLiveSessionRequest request,
            LiveSessionService service,
            CancellationToken ct) =>
            service.ScheduleSessionAsync(batchId, principal, request, ct))
            .RequireAuthorization(AuthorizationPolicies.ApprovedTeacher)
            .Accepts<ScheduleLiveSessionRequest>("application/json")
            .Produces<LiveSessionResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Schedule live session (MVP-06-001)")
            .WithDescription("Schedules a live class session under a batch owned by the authenticated approved teacher.");

        // MVP-06-002 [LIVE01]
        group.MapGet("/batches/{batchId:guid}/sessions", (
            Guid batchId,
            ClaimsPrincipal principal,
            int? page,
            int? pageSize,
            string? status,
            LiveSessionService service,
            CancellationToken ct) =>
            service.ListBatchSessionsAsync(batchId, principal, page, pageSize, status, ct))
            .RequireAuthorization(AuthorizationPolicies.ActiveUser)
            .Produces<LiveSessionPagedResult<LiveSessionResponse>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("List batch live sessions (MVP-06-002)")
            .WithDescription("Lists live class sessions for the owning teacher or an entitled student with bounded pagination.");

        // MVP-06-003 [LIVE07]
        group.MapPatch("/teacher/sessions/{sessionId:guid}", (
            Guid sessionId,
            ClaimsPrincipal principal,
            UpdateLiveSessionRequest request,
            LiveSessionService service,
            CancellationToken ct) =>
            service.UpdateSessionAsync(sessionId, principal, request, ct))
            .RequireAuthorization(AuthorizationPolicies.ApprovedTeacher)
            .Accepts<UpdateLiveSessionRequest>("application/json")
            .Produces<LiveSessionResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Update or reschedule live session (MVP-06-003)")
            .WithDescription("Updates or reschedules an owned live session, records an auditable change log, and notifies enrolled students.");

        // MVP-06-004 [LIVE07]
        group.MapPost("/teacher/sessions/{sessionId:guid}/cancel", (
            Guid sessionId,
            ClaimsPrincipal principal,
            CancelLiveSessionRequest request,
            LiveSessionService service,
            CancellationToken ct) =>
            service.CancelSessionAsync(sessionId, principal, request, ct))
            .RequireAuthorization(AuthorizationPolicies.ApprovedTeacher)
            .Accepts<CancelLiveSessionRequest>("application/json")
            .Produces<LiveSessionResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithSummary("Cancel live session (MVP-06-004)")
            .WithDescription("Cancels an owned live session, closes any active LiveKit room, notifies students, and rejects future joins.");

        // MVP-06-005 [LIVE02-LIVE05]
        group.MapPost("/sessions/{sessionId:guid}/join", (
            Guid sessionId,
            ClaimsPrincipal principal,
            LiveSessionService service,
            CancellationToken ct) =>
            service.JoinSessionAsync(sessionId, principal, ct))
            .RequireAuthorization(AuthorizationPolicies.ActiveUser)
            .Produces<JoinLiveSessionResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithSummary("Join live session (MVP-06-005)")
            .WithDescription("Authenticates the owning teacher or entitled student and issues a short-lived room-scoped LiveKit join token.");

        // MVP-06-006 [LIVE06]
        group.MapPost("/live/provider/events", (
            HttpContext httpContext,
            LiveSessionService service,
            CancellationToken ct) =>
            service.HandleProviderWebhookAsync(httpContext, ct))
            .AllowAnonymous()
            .Produces(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithSummary("Receive LiveKit provider webhooks (MVP-06-006)")
            .WithDescription("Verifies LiveKit webhook JWT signature and SHA-256 raw body hash, deduplicates events, and records attendance intervals.");

        // MVP-06-007 [LIVE06]
        group.MapGet("/teacher/sessions/{sessionId:guid}/attendance", (
            Guid sessionId,
            ClaimsPrincipal principal,
            int? page,
            int? pageSize,
            LiveSessionService service,
            CancellationToken ct) =>
            service.GetSessionAttendanceAsync(sessionId, principal, page, pageSize, ct))
            .RequireAuthorization(AuthorizationPolicies.ApprovedTeacher)
            .Produces<LiveSessionPagedResult<StudentLiveAttendanceSummaryDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get live session attendance (MVP-06-007)")
            .WithDescription("Returns attendance duration and connection intervals for students in an owned live session.");

        // Supporting moderation routes (separate from MVP-06-001..007)
        group.MapPut("/teacher/sessions/{sessionId:guid}/participants/{studentId:guid}/screen-share", (
            Guid sessionId,
            Guid studentId,
            ClaimsPrincipal principal,
            SetParticipantScreenShareRequest request,
            LiveSessionService service,
            CancellationToken ct) =>
            service.SetParticipantScreenShareAsync(sessionId, studentId, principal, request, ct))
            .RequireAuthorization(AuthorizationPolicies.ApprovedTeacher)
            .Accepts<SetParticipantScreenShareRequest>("application/json")
            .Produces<LiveSessionParticipantStateResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .WithSummary("Grant or revoke student screen share")
            .WithDescription("Supporting teacher moderation endpoint: enables or disables screen sharing for an individual student.");

        group.MapPost("/teacher/sessions/{sessionId:guid}/participants/{studentId:guid}/mute", (
            Guid sessionId,
            Guid studentId,
            ClaimsPrincipal principal,
            MuteParticipantTrackRequest request,
            LiveSessionService service,
            CancellationToken ct) =>
            service.MuteParticipantTrackAsync(sessionId, studentId, principal, request, ct))
            .RequireAuthorization(AuthorizationPolicies.ApprovedTeacher)
            .Accepts<MuteParticipantTrackRequest>("application/json")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .WithSummary("Mute participant track")
            .WithDescription("Supporting teacher moderation endpoint: mutes a participant's published audio/video track via LiveKit.");

        group.MapPost("/teacher/sessions/{sessionId:guid}/participants/{studentId:guid}/remove", (
            Guid sessionId,
            Guid studentId,
            ClaimsPrincipal principal,
            RemoveParticipantRequest request,
            LiveSessionService service,
            CancellationToken ct) =>
            service.RemoveParticipantAsync(sessionId, studentId, principal, request, ct))
            .RequireAuthorization(AuthorizationPolicies.ApprovedTeacher)
            .Accepts<RemoveParticipantRequest>("application/json")
            .Produces<LiveSessionParticipantStateResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .WithSummary("Remove participant from session")
            .WithDescription("Supporting teacher moderation endpoint: disconnects a participant and blocks them from rejoining this session.");

        group.MapPost("/teacher/sessions/{sessionId:guid}/end", (
            Guid sessionId,
            ClaimsPrincipal principal,
            LiveSessionService service,
            CancellationToken ct) =>
            service.EndSessionAsync(sessionId, principal, ct))
            .RequireAuthorization(AuthorizationPolicies.ApprovedTeacher)
            .Produces<LiveSessionResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .WithSummary("End active live session")
            .WithDescription("Supporting teacher endpoint: transitions an Active session to Completed, closes the LiveKit room, and reconciles open attendance.");

        return app;
    }
}
