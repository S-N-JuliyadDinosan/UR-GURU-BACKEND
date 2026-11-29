using System;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using URGuru.Api.Persistence;

namespace URGuru.Api.Notifications;

public sealed class NotificationService(
    URGuruDbContext db,
    TimeProvider clock,
    ILogger<NotificationService> logger)
{
    public async Task<IResult> GetNotificationsAsync(
        ClaimsPrincipal principal,
        int? page,
        int? pageSize,
        bool? isRead,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var userId = GetUserId(principal);
        if (userId == Guid.Empty)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: "Invalid or missing token user identifier.");
        }

        if (page.HasValue && page.Value < 1)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Page must be greater than or equal to 1.");
        }

        if (pageSize.HasValue && (pageSize.Value < 1 || pageSize.Value > 100))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "PageSize must be between 1 and 100.");
        }

        int actualPage = page ?? 1;
        int actualPageSize = pageSize ?? 20;

        // Prevent Skip arithmetic overflow on absurdly large page inputs
        if ((long)(actualPage - 1) * actualPageSize > int.MaxValue)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Page index is too large.");
        }

        SetNoStoreHeaders(httpContext);

        var query = db.Notifications.AsNoTracking()
            .Where(n => n.UserId == userId);

        if (isRead.HasValue)
        {
            query = query.Where(n => n.IsRead == isRead.Value);
        }

        int totalCount = await query.CountAsync(ct);
        int totalPages = (int)Math.Ceiling(totalCount / (double)actualPageSize);

        var items = await query
            .OrderByDescending(n => n.CreatedAtUtc)
            .ThenByDescending(n => n.Id)
            .Skip((actualPage - 1) * actualPageSize)
            .Take(actualPageSize)
            .Select(n => new NotificationResponse(
                n.Id,
                n.Type,
                n.Title,
                n.Message,
                n.RelatedEntityType,
                n.RelatedEntityId,
                n.IsRead,
                n.CreatedAtUtc,
                n.ReadAtUtc))
            .ToListAsync(ct);

        return Results.Ok(new NotificationPagedResult<NotificationResponse>(
            items,
            actualPage,
            actualPageSize,
            totalCount,
            totalPages));
    }

    public async Task<IResult> GetUnreadCountAsync(
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var userId = GetUserId(principal);
        if (userId == Guid.Empty)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: "Invalid or missing token user identifier.");
        }

        SetNoStoreHeaders(httpContext);

        // Perform count database-side without loading rows into memory
        int count = await db.Notifications.AsNoTracking()
            .CountAsync(n => n.UserId == userId && !n.IsRead, ct);

        return Results.Ok(new UnreadCountResponse(count));
    }

    public async Task<IResult> MarkAsReadAsync(
        Guid notificationId,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var userId = GetUserId(principal);
        if (userId == Guid.Empty)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: "Invalid or missing token user identifier.");
        }

        if (notificationId == Guid.Empty)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "NotificationId is required.");
        }

        SetNoStoreHeaders(httpContext);

        // Ownership and existence verification: uniform 404 for nonexistent or another user's notification
        var notification = await db.Notifications.AsNoTracking()
            .FirstOrDefaultAsync(n => n.Id == notificationId && n.UserId == userId, ct);

        if (notification is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Notification not found.");
        }

        // Idempotent: Repeated calls succeed without modifying the original ReadAtUtc
        if (notification.IsRead)
        {
            return Results.NoContent();
        }

        var now = clock.GetUtcNow();

        // Concurrency-safe conditional update scoped by owner and IsRead == false
        if (db.Database.IsRelational())
        {
            await db.Notifications
                .Where(n => n.Id == notificationId && n.UserId == userId && !n.IsRead)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(n => n.IsRead, true)
                    .SetProperty(n => n.ReadAtUtc, now), ct);
        }
        else
        {
            var tracked = await db.Notifications
                .FirstOrDefaultAsync(n => n.Id == notificationId && n.UserId == userId, ct);

            if (tracked is not null && !tracked.IsRead)
            {
                tracked.IsRead = true;
                tracked.ReadAtUtc = now;
                await db.SaveChangesAsync(ct);
            }
        }

        logger.LogInformation("Notification {NotificationId} marked as read by user {UserId}", notificationId, userId);
        return Results.NoContent();
    }

    private static Guid GetUserId(ClaimsPrincipal principal)
    {
        var idClaim = principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(idClaim, out var id) ? id : Guid.Empty;
    }

    private static void SetNoStoreHeaders(HttpContext httpContext)
    {
        if (httpContext is not null)
        {
            httpContext.Response.Headers.CacheControl = "no-store";
            httpContext.Response.Headers.Pragma = "no-cache";
        }
    }
}
