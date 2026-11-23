using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Infrastructure.Auth;
using URGuru.Modules.AuditReporting.Infrastructure.Persistence;
using URGuru.Modules.Profiles.Infrastructure.Persistence;

namespace URGuru.Api.Endpoints;

public static class AdminTeacherVerificationEndpoints
{
    public static IEndpointRouteBuilder MapAdminTeacherVerificationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/teachers").WithTags("Teacher review")
            .RequireAuthorization("Admin");
        group.MapGet("/verifications", Queue).WithName("PRO-022");
        group.MapGet("/{teacherId:guid}/verification", Evidence).WithName("PRO-023");
        group.MapPost("/{teacherId:guid}/verification/approve",
            (Guid teacherId, TeacherDecisionRequest request, ClaimsPrincipal principal,
                ProfilesDbContext profiles, AuditReportingDbContext audit,
                AdminAuditCoordinator coordinator, CancellationToken ct) =>
                Decide(teacherId, "Approved", request, principal, profiles, audit, coordinator, ct))
            .WithName("PRO-024");
        group.MapPost("/{teacherId:guid}/verification/request-info",
            (Guid teacherId, TeacherDecisionRequest request, ClaimsPrincipal principal,
                ProfilesDbContext profiles, AuditReportingDbContext audit,
                AdminAuditCoordinator coordinator, CancellationToken ct) =>
                Decide(teacherId, "NeedsInfo", request, principal, profiles, audit, coordinator, ct))
            .WithName("PRO-025");
        group.MapPost("/{teacherId:guid}/verification/reject",
            (Guid teacherId, TeacherDecisionRequest request, ClaimsPrincipal principal,
                ProfilesDbContext profiles, AuditReportingDbContext audit,
                AdminAuditCoordinator coordinator, CancellationToken ct) =>
                Decide(teacherId, "Rejected", request, principal, profiles, audit, coordinator, ct))
            .WithName("PRO-026");
        group.MapPost("/{teacherId:guid}/suspend",
            (Guid teacherId, TeacherDecisionRequest request, ClaimsPrincipal principal,
                ProfilesDbContext profiles, AuditReportingDbContext audit,
                AdminAuditCoordinator coordinator, CancellationToken ct) =>
                ChangeTeacherStatus(teacherId, "Suspended", request, principal, profiles, audit, coordinator, ct))
            .WithName("PRO-027");
        group.MapPost("/{teacherId:guid}/reinstate",
            (Guid teacherId, TeacherDecisionRequest request, ClaimsPrincipal principal,
                ProfilesDbContext profiles, AuditReportingDbContext audit,
                AdminAuditCoordinator coordinator, CancellationToken ct) =>
                ChangeTeacherStatus(teacherId, "Approved", request, principal, profiles, audit, coordinator, ct))
            .WithName("PRO-028");
        group.MapGet("/{teacherId:guid}/verification/history", History).WithName("PRO-029");
        return app;
    }

    private static async Task<IResult> Queue(ClaimsPrincipal principal, ProfilesDbContext profiles,
        string? status, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default)
    {
        if (!IsSteppedUp(principal)) return StepUpRequired();
        if (page < 1 || pageSize is < 1 or > 50) return Results.BadRequest();
        var query = profiles.TeacherVerification.AsNoTracking().AsQueryable();
        query = string.IsNullOrWhiteSpace(status) ? query.Where(v => v.Status == "Submitted")
            : query.Where(v => v.Status == status);
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(v => v.SubmittedAt).ThenBy(v => v.VerificationId)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(v => new { v.VerificationId, v.TeacherId, v.Status, v.EvidenceType,
                v.SubmittedAt, v.ReviewedAt }).ToArrayAsync(cancellationToken);
        return Results.Ok(new { items, total, page, pageSize });
    }

    private static async Task<IResult> Evidence(Guid teacherId, ClaimsPrincipal principal,
        ProfilesDbContext profiles, CancellationToken cancellationToken)
    {
        if (!IsSteppedUp(principal)) return StepUpRequired();
        var verification = await profiles.TeacherVerification.AsNoTracking()
            .Where(v => v.TeacherId == teacherId)
            .OrderByDescending(v => v.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        if (verification is null) return Results.NotFound();
        var documents = await profiles.VerificationEvidence.AsNoTracking()
            .Where(d => d.TeacherVerificationId == verification.VerificationId)
            .Select(d => new { d.EvidenceId, d.EvidenceType, d.UploadedAt, d.UploadId })
            .ToArrayAsync(cancellationToken);
        return Results.Ok(new { verification.VerificationId, verification.TeacherId,
            verification.Status, verification.SubmittedAt,
            documents = documents.Select(d => new { d.EvidenceId, d.EvidenceType,
                d.UploadedAt, downloadUrl = $"/api/v1/private-evidence/{d.UploadId}" }) });
    }

    private static async Task<IResult> Decide(Guid teacherId, string outcome,
        TeacherDecisionRequest request, ClaimsPrincipal principal, ProfilesDbContext profiles,
        AuditReportingDbContext audit, AdminAuditCoordinator coordinator,
        CancellationToken cancellationToken)
    {
        if (!IsSteppedUp(principal)) return StepUpRequired();
        if (!ValidReason(request.Reason)) return Results.BadRequest(new { error = "Audit reason is required." });
        var teacher = await profiles.TeacherProfile.SingleOrDefaultAsync(t => t.TeacherId == teacherId,
            cancellationToken);
        if (teacher is null) return Results.NotFound();
        var verification = await profiles.TeacherVerification
            .Where(v => v.TeacherId == teacherId && v.Status == "Submitted")
            .OrderByDescending(v => v.SubmittedAt).FirstOrDefaultAsync(cancellationToken);
        if (verification is null) return Results.Conflict(new { error = "No submitted verification is awaiting review." });
        var actorId = IdentityEndpoints.UserId(principal)!.Value;
        verification.Status = outcome;
        verification.ReviewerUserId = actorId;
        verification.ReviewedAt = DateTime.UtcNow;
        teacher.ApprovalStatus = outcome == "Approved" ? "Approved" :
            outcome == "Rejected" ? "Rejected" : "Pending";
        if (outcome == "Approved") teacher.VerifiedAt = DateTime.UtcNow;
        teacher.UpdatedAt = DateTime.UtcNow;
        await coordinator.SaveProfilesAsync(profiles, audit, actorId,
            "TeacherVerification" + outcome, "TeacherVerification", verification.VerificationId,
            request.Reason, cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> ChangeTeacherStatus(Guid teacherId, string outcome,
        TeacherDecisionRequest request, ClaimsPrincipal principal, ProfilesDbContext profiles,
        AuditReportingDbContext audit, AdminAuditCoordinator coordinator,
        CancellationToken cancellationToken)
    {
        if (!IsSteppedUp(principal)) return StepUpRequired();
        if (!ValidReason(request.Reason)) return Results.BadRequest(new { error = "Audit reason is required." });
        var teacher = await profiles.TeacherProfile.SingleOrDefaultAsync(t => t.TeacherId == teacherId,
            cancellationToken);
        if (teacher is null) return Results.NotFound();
        if (outcome == "Suspended" && teacher.ApprovalStatus != "Approved")
            return Results.Conflict(new { error = "Only an approved teacher can be suspended." });
        if (outcome == "Approved")
        {
            if (teacher.ApprovalStatus != "Suspended")
                return Results.Conflict(new { error = "Teacher is not suspended." });
            if (!await profiles.TeacherVerification.AnyAsync(v => v.TeacherId == teacherId &&
                    v.Status == "Approved" && (v.ExpiresAt == null || v.ExpiresAt > DateTime.UtcNow), cancellationToken))
                return Results.Conflict(new { error = "A current approved verification is required." });
        }
        teacher.ApprovalStatus = outcome;
        teacher.UpdatedAt = DateTime.UtcNow;
        await coordinator.SaveProfilesAsync(profiles, audit, IdentityEndpoints.UserId(principal)!.Value,
            "Teacher" + outcome, "TeacherProfile", teacherId, request.Reason, cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> History(Guid teacherId, ClaimsPrincipal principal,
        ProfilesDbContext profiles, AuditReportingDbContext audit, AdminAuditCoordinator coordinator,
        CancellationToken cancellationToken)
    {
        if (!IsSteppedUp(principal)) return StepUpRequired();
        if (!await profiles.TeacherProfile.AnyAsync(t => t.TeacherId == teacherId, cancellationToken))
            return Results.NotFound();
        var versions = await profiles.TeacherVerification.AsNoTracking()
            .Where(v => v.TeacherId == teacherId).OrderByDescending(v => v.CreatedAt).Take(100)
            .Select(v => new { v.VerificationId, v.Status, v.SubmittedAt, v.ReviewedAt,
                v.ReviewerUserId, v.ExpiresAt }).ToArrayAsync(cancellationToken);
        var ids = versions.Select(v => (Guid?)v.VerificationId).ToArray();
        var decisions = await (from eventRow in audit.AuditEvent.AsNoTracking()
                               join reason in audit.AuditReason.AsNoTracking() on eventRow.AuditId equals reason.AuditId
                               where eventRow.EntityType == "TeacherVerification" && ids.Contains(eventRow.EntityId)
                               select new { eventRow.EntityId, eventRow.Action, reason.ProtectedText })
            .ToArrayAsync(cancellationToken);
        return Results.Ok(versions.Select(v => new { v.VerificationId, v.Status, v.SubmittedAt,
            v.ReviewedAt, v.ReviewerUserId, v.ExpiresAt,
            decisions = decisions.Where(d => d.EntityId == v.VerificationId)
                .Select(d => new { d.Action, reason = coordinator.UnprotectReason(d.ProtectedText) }) }));
    }

    private static bool IsSteppedUp(ClaimsPrincipal principal) =>
        IdentityEndpoints.UserId(principal) is not null && principal.HasClaim("amr", "mfa");
    private static bool ValidReason(string? reason) => reason is { Length: >= 5 and <= 500 };
    private static IResult StepUpRequired() => Results.Problem("MFA step-up is required.", statusCode: 403);

    public sealed record TeacherDecisionRequest(string Reason);
}
