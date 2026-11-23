using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Infrastructure.Auth;
using URGuru.Api.Infrastructure.Evidence;
using URGuru.Modules.AuditReporting.Infrastructure.Persistence;
using URGuru.Modules.Profiles.Domain.Entities;
using URGuru.Modules.Profiles.Infrastructure.Persistence;

namespace URGuru.Api.Endpoints;

public static class IdentityCheckEndpoints
{
    public static IEndpointRouteBuilder MapIdentityCheckEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/identity-checks/me", GetOwnStatus)
            .RequireAuthorization("StudentOrTeacher").WithTags("Identity checks").WithName("PRO-030");
        app.MapPost("/api/v1/identity-checks", Start)
            .RequireAuthorization("StudentOrTeacher").WithTags("Identity checks").WithName("PRO-031");
        app.MapPost("/api/v1/identity-checks/{checkId:guid}/documents/upload-init", StartUpload)
            .RequireAuthorization("StudentOrTeacher").WithTags("Identity checks").WithName("PRO-032");
        app.MapPost("/api/v1/identity-checks/{checkId:guid}/documents/complete", CompleteUpload)
            .RequireAuthorization("StudentOrTeacher").WithTags("Identity checks").WithName("PRO-033");
        app.MapGet("/api/v1/admin/identity-checks", Queue)
            .RequireAuthorization("Admin").WithTags("Admin identity checks").WithName("PRO-034");
        app.MapPost("/api/v1/admin/identity-checks/{checkId:guid}/decide", Decide)
            .RequireAuthorization("Admin").WithTags("Admin identity checks").WithName("PRO-035");
        return app;
    }

    private static async Task<IResult> GetOwnStatus(ClaimsPrincipal principal, ProfilesDbContext profiles,
        CancellationToken cancellationToken)
    {
        var userId = IdentityEndpoints.UserId(principal);
        if (userId is null) return Results.Unauthorized();
        var check = await profiles.IdentityCheck.AsNoTracking().Where(c => c.UserId == userId)
            .OrderByDescending(c => c.RequestedAt).ThenByDescending(c => c.IdentityCheckId)
            .Select(c => new { c.IdentityCheckId, c.CheckType, c.Status, c.VerificationMethod,
                c.RequestedAt, c.VerifiedAt, c.CompletedAt, c.FailureReasonCode })
            .FirstOrDefaultAsync(cancellationToken);
        return Results.Ok(new { latest = check });
    }

    private static async Task<IResult> Start(StartIdentityCheckRequest request, ClaimsPrincipal principal,
        ProfilesDbContext profiles, CancellationToken cancellationToken)
    {
        var userId = IdentityEndpoints.UserId(principal);
        if (userId is null) return Results.Unauthorized();
        if (request.CheckType is not ("Document" or "Alternative") ||
            request.VerificationMethod is not { Length: > 0 and <= 48 })
            return Results.BadRequest(new { error = "Choose a document or alternative verification method." });
        if (await profiles.IdentityCheck.AnyAsync(c => c.UserId == userId &&
                (c.Status == "PendingEvidence" || c.Status == "Submitted"), cancellationToken))
            return Results.Conflict(new { error = "An identity check is already in progress." });
        var check = new IdentityCheck { IdentityCheckId = Guid.NewGuid(), UserId = userId,
            CheckType = request.CheckType, VerificationMethod = request.VerificationMethod,
            Status = "PendingEvidence", RequestedAt = DateTime.UtcNow };
        profiles.IdentityCheck.Add(check);
        await profiles.SaveChangesAsync(cancellationToken);
        return Results.Accepted($"/api/v1/identity-checks/{check.IdentityCheckId}",
            new { check.IdentityCheckId, check.Status });
    }

    private static async Task<IResult> StartUpload(Guid checkId, ClaimsPrincipal principal,
        ProfilesDbContext profiles, PrivateEvidenceStore evidence, CancellationToken cancellationToken)
    {
        var userId = IdentityEndpoints.UserId(principal);
        if (userId is null) return Results.Unauthorized();
        var check = await profiles.IdentityCheck.AsNoTracking().SingleOrDefaultAsync(c =>
            c.IdentityCheckId == checkId && c.UserId == userId, cancellationToken);
        if (check is null) return Results.NotFound();
        if (check.Status != "PendingEvidence")
            return Results.Conflict(new { error = "This check is not accepting documents." });
        return Results.Ok(evidence.Authorize(userId.Value, "IdentityCheck"));
    }

    private static async Task<IResult> CompleteUpload(Guid checkId, CompleteIdentityUpload request,
        ClaimsPrincipal principal, ProfilesDbContext profiles, PrivateEvidenceStore evidence,
        CancellationToken cancellationToken)
    {
        var userId = IdentityEndpoints.UserId(principal);
        if (userId is null) return Results.Unauthorized();
        var check = await profiles.IdentityCheck.SingleOrDefaultAsync(c =>
            c.IdentityCheckId == checkId && c.UserId == userId, cancellationToken);
        if (check is null) return Results.NotFound();
        if (check.Status != "PendingEvidence")
            return Results.Conflict(new { error = "This check is not accepting documents." });
        if (request.EvidenceType is not { Length: > 0 and <= 48 } ||
            !await evidence.OwnsAsync(request.UploadId, userId.Value, "IdentityCheck", cancellationToken))
            return Results.BadRequest(new { error = "Uploaded identity evidence is required." });
        if (await profiles.VerificationEvidence.AnyAsync(e => e.UploadId == request.UploadId, cancellationToken))
            return Results.Conflict(new { error = "Document was already attached." });
        profiles.VerificationEvidence.Add(new VerificationEvidence { EvidenceId = Guid.NewGuid(),
            IdentityCheckId = check.IdentityCheckId, UploadId = request.UploadId,
            EvidenceType = request.EvidenceType, UploadedAt = DateTime.UtcNow });
        check.RestrictedEvidenceRef = "evidence:" + request.UploadId.ToString("N");
        check.Status = "Submitted";
        await profiles.SaveChangesAsync(cancellationToken);
        return Results.Accepted($"/api/v1/identity-checks/me", new { check.IdentityCheckId, check.Status });
    }

    private static async Task<IResult> Queue(ClaimsPrincipal principal, ProfilesDbContext profiles,
        string? status, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default)
    {
        if (!principal.HasClaim("amr", "mfa")) return StepUpRequired();
        if (page < 1 || pageSize is < 1 or > 50) return Results.BadRequest();
        var query = profiles.IdentityCheck.AsNoTracking().AsQueryable();
        query = string.IsNullOrWhiteSpace(status) ? query.Where(c => c.Status == "Submitted")
            : query.Where(c => c.Status == status);
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(c => c.RequestedAt).ThenBy(c => c.IdentityCheckId)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(c => new { c.IdentityCheckId, c.UserId, c.CheckType, c.Status,
                c.VerificationMethod, c.RequestedAt }).ToArrayAsync(cancellationToken);
        return Results.Ok(new { items, total, page, pageSize });
    }

    private static async Task<IResult> Decide(Guid checkId, DecideIdentityCheckRequest request,
        ClaimsPrincipal principal, ProfilesDbContext profiles, AuditReportingDbContext audit,
        AdminAuditCoordinator coordinator, CancellationToken cancellationToken)
    {
        if (!principal.HasClaim("amr", "mfa")) return StepUpRequired();
        if (request.Decision is not ("Approved" or "Rejected" or "Exempt" or "NeedsInfo") ||
            request.Reason is not { Length: >= 5 and <= 500 })
            return Results.BadRequest(new { error = "Decision and audit reason are required." });
        var check = await profiles.IdentityCheck.SingleOrDefaultAsync(c => c.IdentityCheckId == checkId,
            cancellationToken);
        if (check is null) return Results.NotFound();
        if (check.Status != "Submitted")
            return Results.Conflict(new { error = "Only a submitted check can be decided." });
        if (request.Decision == "Approved" &&
            !await profiles.VerificationEvidence.AnyAsync(e => e.IdentityCheckId == checkId, cancellationToken))
            return Results.Conflict(new { error = "Approval requires verified evidence." });
        check.Status = request.Decision;
        check.CompletedAt = DateTime.UtcNow;
        check.VerifiedAt = request.Decision is "Approved" or "Exempt" ? DateTime.UtcNow : null;
        check.FailureReasonCode = request.Decision == "Rejected" ? "ReviewRejected" : null;
        await coordinator.SaveProfilesAsync(profiles, audit, IdentityEndpoints.UserId(principal)!.Value,
            "IdentityCheck" + request.Decision, "IdentityCheck", checkId,
            request.Reason, cancellationToken);
        return Results.NoContent();
    }

    private static IResult StepUpRequired() => Results.Problem("MFA step-up is required.", statusCode: 403);

    public sealed record StartIdentityCheckRequest(string? CheckType, string? VerificationMethod);
    public sealed record CompleteIdentityUpload(Guid UploadId, string? EvidenceType);
    public sealed record DecideIdentityCheckRequest(string? Decision, string? Reason);
}
