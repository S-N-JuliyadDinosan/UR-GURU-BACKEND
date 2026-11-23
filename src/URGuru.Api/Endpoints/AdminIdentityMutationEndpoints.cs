using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Infrastructure.Auth;
using URGuru.Modules.AuditReporting.Infrastructure.Persistence;
using URGuru.Modules.Identity.Infrastructure.Persistence;

namespace URGuru.Api.Endpoints;

public static class AdminIdentityMutationEndpoints
{
    public static IEndpointRouteBuilder MapAdminIdentityMutationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/users").WithTags("Admin identity")
            .RequireAuthorization("Admin");
        group.MapPatch("/{userId:guid}/status", ChangeStatus).WithName("IDE-025");
        group.MapPost("/{userId:guid}/roles", GrantRole).WithName("IDE-027");
        group.MapDelete("/{userId:guid}/roles/{roleCode}", RevokeRole).WithName("IDE-028");
        group.MapPost("/{userId:guid}/sessions/revoke", RevokeAllSessions).WithName("IDE-030");
        return app;
    }

    private static async Task<IResult> ChangeStatus(Guid userId, ChangeStatusRequest request,
        ClaimsPrincipal principal, IdentityDbContext identity, AuditReportingDbContext audit,
        AdminAuditCoordinator coordinator, CancellationToken cancellationToken)
    {
        var actorId = IdentityEndpoints.UserId(principal);
        if (actorId is null || !principal.HasClaim("amr", "mfa")) return StepUpRequired();
        if (!ValidReason(request.Reason) || request.Status is not ("Active" or "Suspended" or "Locked"))
            return Results.BadRequest(new { error = "A valid status and audit reason are required." });
        var user = await identity.UserAccount.SingleOrDefaultAsync(u => u.UserId == userId, cancellationToken);
        if (user is null) return Results.NotFound();
        if (request.Status == "Active" && user.EmailVerifiedAt is null)
            return Results.Conflict(new { error = "An unverified account cannot be activated." });
        if (user.AccountStatus == request.Status) return Results.NoContent();
        user.AccountStatus = request.Status;
        user.UpdatedAt = DateTime.UtcNow;
        user.DeactivatedAt = request.Status == "Active" ? null : DateTime.UtcNow;
        if (request.Status != "Active")
            foreach (var session in await identity.AuthSession.Where(s => s.UserId == userId && s.RevokedAt == null)
                         .ToArrayAsync(cancellationToken)) session.RevokedAt = DateTime.UtcNow;
        await coordinator.SaveAsync(identity, audit, actorId.Value, "UserStatusChanged", "UserAccount",
            userId, request.Reason, cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> GrantRole(Guid userId, GrantRoleRequest request,
        ClaimsPrincipal principal, IdentityDbContext identity, AuditReportingDbContext audit,
        AdminAuditCoordinator coordinator, CancellationToken cancellationToken)
    {
        var actorId = IdentityEndpoints.UserId(principal);
        if (actorId is null || !principal.HasClaim("amr", "mfa")) return StepUpRequired();
        if (!ValidReason(request.Reason) || string.IsNullOrWhiteSpace(request.RoleCode))
            return Results.BadRequest(new { error = "Role and audit reason are required." });
        if (!await identity.UserAccount.AnyAsync(u => u.UserId == userId, cancellationToken))
            return Results.NotFound();
        var role = await identity.Role.SingleOrDefaultAsync(r => r.Code == request.RoleCode && r.IsActive == true,
            cancellationToken);
        if (role is null) return Results.BadRequest(new { error = "Unknown or inactive role." });
        var assignment = await identity.UserRole.SingleOrDefaultAsync(r => r.UserId == userId && r.RoleId == role.RoleId,
            cancellationToken);
        if (assignment?.RevokedAt is null && assignment is not null)
            return Results.Conflict(new { error = "Role is already granted." });
        if (assignment is null)
        {
            assignment = new() { UserRoleId = Guid.NewGuid(), UserId = userId, RoleId = role.RoleId };
            identity.UserRole.Add(assignment);
        }
        assignment.AssignedAt = DateTime.UtcNow;
        assignment.AssignedByUserId = actorId;
        assignment.RevokedAt = null;
        foreach (var session in await identity.AuthSession.Where(s => s.UserId == userId && s.RevokedAt == null)
                     .ToArrayAsync(cancellationToken)) session.RevokedAt = DateTime.UtcNow;
        await coordinator.SaveAsync(identity, audit, actorId.Value, "RoleGranted", "UserAccount",
            userId, request.Reason, cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> RevokeRole(Guid userId, string roleCode,
        [FromHeader(Name = "X-Audit-Reason")] string? reason,
        ClaimsPrincipal principal, IdentityDbContext identity, AuditReportingDbContext audit,
        AdminAuditCoordinator coordinator, CancellationToken cancellationToken)
    {
        var actorId = IdentityEndpoints.UserId(principal);
        if (actorId is null || !principal.HasClaim("amr", "mfa")) return StepUpRequired();
        if (!ValidReason(reason)) return Results.BadRequest(new { error = "X-Audit-Reason is required." });
        var role = await identity.Role.SingleOrDefaultAsync(r => r.Code == roleCode, cancellationToken);
        if (role is null) return Results.NotFound();
        var assignment = await identity.UserRole.SingleOrDefaultAsync(r =>
            r.UserId == userId && r.RoleId == role.RoleId && r.RevokedAt == null, cancellationToken);
        if (assignment is null) return Results.NotFound();
        if (roleCode == "Admin")
        {
            if (actorId == userId) return Results.Conflict(new { error = "Cannot revoke your own admin role." });
            var activeAdmins = await identity.UserRole.CountAsync(r => r.RoleId == role.RoleId && r.RevokedAt == null,
                cancellationToken);
            if (activeAdmins <= 1) return Results.Conflict(new { error = "Cannot remove the last admin." });
        }
        assignment.RevokedAt = DateTime.UtcNow;
        foreach (var session in await identity.AuthSession.Where(s => s.UserId == userId && s.RevokedAt == null)
                     .ToArrayAsync(cancellationToken)) session.RevokedAt = DateTime.UtcNow;
        await coordinator.SaveAsync(identity, audit, actorId.Value, "RoleRevoked", "UserAccount",
            userId, reason!, cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> RevokeAllSessions(Guid userId, RevokeSessionsRequest request,
        ClaimsPrincipal principal, IdentityDbContext identity, AuditReportingDbContext audit,
        AdminAuditCoordinator coordinator, CancellationToken cancellationToken)
    {
        var actorId = IdentityEndpoints.UserId(principal);
        if (actorId is null || !principal.HasClaim("amr", "mfa")) return StepUpRequired();
        if (!ValidReason(request.Reason)) return Results.BadRequest(new { error = "Audit reason is required." });
        if (!await identity.UserAccount.AnyAsync(u => u.UserId == userId, cancellationToken)) return Results.NotFound();
        foreach (var session in await identity.AuthSession.Where(s => s.UserId == userId && s.RevokedAt == null)
                     .ToArrayAsync(cancellationToken)) session.RevokedAt = DateTime.UtcNow;
        await coordinator.SaveAsync(identity, audit, actorId.Value, "SessionsRevoked", "UserAccount",
            userId, request.Reason, cancellationToken);
        return Results.NoContent();
    }

    private static bool ValidReason(string? reason) => reason is { Length: >= 5 and <= 500 };
    private static IResult StepUpRequired() => Results.Problem("MFA step-up is required.", statusCode: 403);

    public sealed record ChangeStatusRequest(string Status, string Reason);
    public sealed record GrantRoleRequest(string RoleCode, string Reason);
    public sealed record RevokeSessionsRequest(string Reason);
}
