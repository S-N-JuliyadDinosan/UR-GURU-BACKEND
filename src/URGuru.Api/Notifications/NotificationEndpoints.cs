using System;
using System.Security.Claims;
using System.Threading;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using URGuru.BuildingBlocks.Security;

namespace URGuru.Api.Notifications;

public static class NotificationEndpoints
{
    public static IEndpointRouteBuilder MapNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        var notificationsGroup = app.MapGroup("/api/v1/notifications").WithTags("Notifications");

        // Enforce Cache-Control: no-store and Pragma: no-cache across all notification responses
        notificationsGroup.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            context.HttpContext.Response.Headers.Pragma = "no-cache";
            return await next(context);
        });

        // MVP-12-001: List my notifications
        notificationsGroup.MapGet("/", (
            ClaimsPrincipal principal,
            int? page,
            int? pageSize,
            bool? isRead,
            HttpContext httpContext,
            NotificationService service,
            CancellationToken ct) =>
            service.GetNotificationsAsync(principal, page, pageSize, isRead, httpContext, ct))
            .RequireAuthorization(AuthorizationPolicies.ActiveUser)
            .Produces<NotificationPagedResult<NotificationResponse>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .WithSummary("List my notifications")
            .WithDescription("Returns a bounded paged list of system-generated notifications for the authenticated active user with optional read status filtering.");

        // MVP-12-002: Get unread count
        notificationsGroup.MapGet("/unread-count", (
            ClaimsPrincipal principal,
            HttpContext httpContext,
            NotificationService service,
            CancellationToken ct) =>
            service.GetUnreadCountAsync(principal, httpContext, ct))
            .RequireAuthorization(AuthorizationPolicies.ActiveUser)
            .Produces<UnreadCountResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .WithSummary("Get unread count")
            .WithDescription("Returns the count of unread notifications for the authenticated active user.");

        // MVP-12-003: Mark notification read
        notificationsGroup.MapPatch("/{notificationId:guid}/read", (
            Guid notificationId,
            ClaimsPrincipal principal,
            HttpContext httpContext,
            NotificationService service,
            CancellationToken ct) =>
            service.MarkAsReadAsync(notificationId, principal, httpContext, ct))
            .RequireAuthorization(AuthorizationPolicies.ActiveUser)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Mark notification read")
            .WithDescription("Marks an unread notification as read for the authenticated active user in a concurrency-safe manner.");

        return app;
    }
}
