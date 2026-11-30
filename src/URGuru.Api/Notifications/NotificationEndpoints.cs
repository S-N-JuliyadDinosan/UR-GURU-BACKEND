using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Classes;
using URGuru.Api.Common;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Security;

namespace URGuru.Api.Notifications;

public sealed record NotificationDto(Guid Id, string Type, string Title, string Message, string? RelatedEntityType,
    Guid? RelatedEntityId, bool IsRead, DateTimeOffset CreatedAtUtc, DateTimeOffset? ReadAtUtc);
public sealed record UnreadCountResponse(int UnreadCount);

public static class NotificationEndpoints
{
    public static IEndpointRouteBuilder MapNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/notifications").WithTags("Notifications").NoStore()
            .RequireAuthorization(AuthorizationPolicies.ActiveUser);
        group.MapGet("", List).Produces<PagedResult<NotificationDto>>(200).ProducesProblem(400)
            .WithSummary("List my notifications");
        group.MapGet("/unread-count", Unread).Produces<UnreadCountResponse>(200).WithSummary("Get unread count");
        group.MapPatch("/{notificationId:guid}/read", MarkRead).Produces<NotificationDto>(200).ProducesProblem(404)
            .WithSummary("Mark notification read").WithDescription("Only the owner can mark a notification read.");
        group.MapPost("/read-all", MarkAllRead).Produces<UnreadCountResponse>(200).WithSummary("Mark all read");
        return app;
    }

    private static async Task<IResult> List(int? page, int? pageSize, bool? unreadOnly, string? type,
        ClaimsPrincipal principal, URGuruDbContext db, CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        var userId = principal.UserId() ?? Guid.Empty;
        var query = db.Notifications.AsNoTracking().Where(n => n.UserId == userId);
        if (unreadOnly == true) query = query.Where(n => !n.IsRead);
        if (ApiCommon.Clean(type) is { } t) query = query.Where(n => n.Type == t);
        return Results.Ok(await query.OrderByDescending(n => n.CreatedAtUtc).ThenBy(n => n.Id)
            .Select(n => new NotificationDto(n.Id, n.Type, n.Title, n.Message, n.RelatedEntityType, n.RelatedEntityId,
                n.IsRead, n.CreatedAtUtc, n.ReadAtUtc)).ToPagedAsync(p, size, ct));
    }

    private static async Task<IResult> Unread(ClaimsPrincipal principal, URGuruDbContext db, CancellationToken ct)
    {
        var userId = principal.UserId() ?? Guid.Empty;
        return Results.Ok(new UnreadCountResponse(await db.Notifications.CountAsync(n => n.UserId == userId && !n.IsRead, ct)));
    }

    private static async Task<IResult> MarkRead(Guid notificationId, ClaimsPrincipal principal, URGuruDbContext db,
        TimeProvider time, CancellationToken ct)
    {
        var userId = principal.UserId() ?? Guid.Empty;
        var n = await db.Notifications.SingleOrDefaultAsync(x => x.Id == notificationId && x.UserId == userId, ct);
        if (n is null) return ApiCommon.NotFound("Notification");
        if (!n.IsRead)
        {
            n.IsRead = true;
            n.ReadAtUtc = time.GetUtcNow();
            await db.SaveChangesAsync(ct);
        }
        return Results.Ok(new NotificationDto(n.Id, n.Type, n.Title, n.Message, n.RelatedEntityType, n.RelatedEntityId,
            n.IsRead, n.CreatedAtUtc, n.ReadAtUtc));
    }

    private static async Task<IResult> MarkAllRead(ClaimsPrincipal principal, URGuruDbContext db, TimeProvider time,
        CancellationToken ct)
    {
        var userId = principal.UserId() ?? Guid.Empty;
        var now = time.GetUtcNow();
        foreach (var n in await db.Notifications.Where(x => x.UserId == userId && !x.IsRead).Take(1000).ToListAsync(ct))
        {
            n.IsRead = true;
            n.ReadAtUtc = now;
        }
        await db.SaveChangesAsync(ct);
        return Results.Ok(new UnreadCountResponse(await db.Notifications.CountAsync(n => n.UserId == userId && !n.IsRead, ct)));
    }
}
