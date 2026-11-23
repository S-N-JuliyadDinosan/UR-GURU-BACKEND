using Microsoft.EntityFrameworkCore;
using URGuru.Modules.Identity.Infrastructure.Persistence;

namespace URGuru.Api.Endpoints;

public static class AdminIdentityReadEndpoints
{
    public static IEndpointRouteBuilder MapAdminIdentityReadEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin").WithTags("Admin identity").RequireAuthorization("Admin");
        group.MapGet("/users", SearchUsers).WithName("IDE-023");
        group.MapGet("/users/{userId:guid}", GetUser).WithName("IDE-024");
        group.MapGet("/roles", GetRoles).WithName("IDE-026");
        group.MapGet("/users/{userId:guid}/sessions", GetUserSessions).WithName("IDE-029");
        return app;
    }

    private static async Task<IResult> SearchUsers(IdentityDbContext identity,
        string? status, string? roleCode, bool? emailVerified, bool? phoneVerified,
        int page = 1, int pageSize = 20, CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 50) return Results.BadRequest();
        var query = identity.UserAccount.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(u => u.AccountStatus == status);
        if (emailVerified.HasValue)
            query = emailVerified.Value ? query.Where(u => u.EmailVerifiedAt != null)
                : query.Where(u => u.EmailVerifiedAt == null);
        if (phoneVerified.HasValue)
            query = phoneVerified.Value ? query.Where(u => u.PhoneVerifiedAt != null)
                : query.Where(u => u.PhoneVerifiedAt == null);
        if (!string.IsNullOrWhiteSpace(roleCode))
        {
            var userIds = await (from assignment in identity.UserRole.AsNoTracking()
                                 join role in identity.Role.AsNoTracking() on assignment.RoleId equals role.RoleId
                                 where assignment.RevokedAt == null && role.Code == roleCode
                                 select assignment.UserId).Distinct().ToArrayAsync(cancellationToken);
            query = query.Where(u => userIds.Contains(u.UserId));
        }
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(u => u.CreatedAt).ThenBy(u => u.UserId)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(u => new { u.UserId, u.Email, u.Phone, u.DisplayName, u.AccountStatus,
                u.EmailVerifiedAt, u.PhoneVerifiedAt, u.CreatedAt, u.LastLoginAt })
            .ToArrayAsync(cancellationToken);
        return Results.Ok(new { items, total, page, pageSize });
    }

    private static async Task<IResult> GetUser(Guid userId, IdentityDbContext identity,
        CancellationToken cancellationToken)
    {
        var user = await identity.UserAccount.AsNoTracking().Where(u => u.UserId == userId)
            .Select(u => new { u.UserId, u.Email, u.Phone, u.DisplayName, u.AccountStatus,
                u.EmailVerifiedAt, u.PhoneVerifiedAt, u.CreatedAt, u.LastLoginAt,
                u.DeactivatedAt, u.LockoutUntil }).SingleOrDefaultAsync(cancellationToken);
        if (user is null) return Results.NotFound();
        var roles = await (from assignment in identity.UserRole.AsNoTracking()
                           join role in identity.Role.AsNoTracking() on assignment.RoleId equals role.RoleId
                           where assignment.UserId == userId && assignment.RevokedAt == null && role.Code != null
                           select role.Code!).ToArrayAsync(cancellationToken);
        return Results.Ok(new { account = user, roles });
    }

    private static async Task<IResult> GetRoles(IdentityDbContext identity, CancellationToken cancellationToken)
    {
        var roles = await identity.Role.AsNoTracking().OrderBy(r => r.Code)
            .Select(r => new { r.Code, r.Description, r.IsActive }).ToArrayAsync(cancellationToken);
        return Results.Ok(roles);
    }

    private static async Task<IResult> GetUserSessions(Guid userId, IdentityDbContext identity,
        CancellationToken cancellationToken)
    {
        if (!await identity.UserAccount.AnyAsync(u => u.UserId == userId, cancellationToken))
            return Results.NotFound();
        var sessions = await identity.AuthSession.AsNoTracking().Where(s => s.UserId == userId)
            .OrderByDescending(s => s.CreatedAt)
            .Select(s => new { s.SessionId, s.DeviceLabel, s.CreatedAt, s.ExpiresAt,
                s.LastUsedAt, s.RevokedAt }).ToArrayAsync(cancellationToken);
        return Results.Ok(sessions);
    }
}
