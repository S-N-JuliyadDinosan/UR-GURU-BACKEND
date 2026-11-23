using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Infrastructure.Evidence;
using URGuru.Modules.Catalog.Infrastructure.Persistence;
using URGuru.Modules.Profiles.Domain.Entities;
using URGuru.Modules.Profiles.Infrastructure.Persistence;

namespace URGuru.Api.Endpoints;

public static class TeacherVerificationEndpoints
{
    public static IEndpointRouteBuilder MapTeacherVerificationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/teachers/me").WithTags("Teacher verification")
            .RequireAuthorization("Teacher");
        group.MapPost("/subjects", RequestSubject).WithName("PRO-010");
        group.MapPost("/verification", Submit).WithName("PRO-013");
        group.MapPost("/verification/documents/upload-init", StartUpload).WithName("PRO-014");
        group.MapPost("/verification/documents/complete", CompleteUpload).WithName("PRO-015");
        group.MapPost("/verification/resubmit", Resubmit).WithName("PRO-016");
        return app;
    }

    private static async Task<IResult> RequestSubject(RequestTeachingSubject request,
        ClaimsPrincipal principal, ProfilesDbContext profiles, CatalogDbContext catalog,
        PrivateEvidenceStore evidence, CancellationToken cancellationToken)
    {
        var teacher = await TeacherSelfEndpoints.OwnProfile(principal, profiles, cancellationToken);
        var userId = IdentityEndpoints.UserId(principal);
        if (teacher is null || userId is null) return Results.NotFound();
        if (request.MediumCode is not { Length: > 0 and <= 8 } ||
            !await catalog.Subject.AnyAsync(s => s.SubjectId == request.SubjectId && s.IsActive == true, cancellationToken))
            return Results.BadRequest(new { error = "An active subject and medium are required." });
        if (!await evidence.OwnsAsync(request.EvidenceUploadId, userId.Value,
                "TeacherVerification", cancellationToken))
            return Results.BadRequest(new { error = "Private qualification evidence is required." });
        var existing = await profiles.TeacherSubject.SingleOrDefaultAsync(s => s.TeacherId == teacher.TeacherId &&
            s.SubjectId == request.SubjectId && s.MediumCode == request.MediumCode, cancellationToken);
        if (existing is not null && existing.ApprovalStatus != "Withdrawn")
            return Results.Conflict(new { error = "Subject authorization already exists." });
        var subject = existing ?? new TeacherSubject { TeacherSubjectId = Guid.NewGuid(),
            TeacherId = teacher.TeacherId, SubjectId = request.SubjectId,
            MediumCode = request.MediumCode };
        subject.ApprovalStatus = "Pending";
        subject.QualificationEvidenceRef = "evidence:" + request.EvidenceUploadId.ToString("N");
        if (existing is null) profiles.TeacherSubject.Add(subject);
        await profiles.SaveChangesAsync(cancellationToken);
        return Results.Accepted($"/api/v1/teachers/me/subjects", new { subject.TeacherSubjectId });
    }

    private static async Task<IResult> StartUpload(ClaimsPrincipal principal,
        ProfilesDbContext profiles, PrivateEvidenceStore evidence, CancellationToken cancellationToken)
    {
        var teacher = await TeacherSelfEndpoints.OwnProfile(principal, profiles, cancellationToken);
        var userId = IdentityEndpoints.UserId(principal);
        if (teacher is null || userId is null) return Results.NotFound();
        return Results.Ok(evidence.Authorize(userId.Value, "TeacherVerification"));
    }

    private static async Task<IResult> CompleteUpload(CompleteVerificationUpload request,
        ClaimsPrincipal principal, ProfilesDbContext profiles, PrivateEvidenceStore evidence,
        CancellationToken cancellationToken)
    {
        var teacher = await TeacherSelfEndpoints.OwnProfile(principal, profiles, cancellationToken);
        var userId = IdentityEndpoints.UserId(principal);
        if (teacher is null || userId is null) return Results.NotFound();
        if (request.EvidenceType is not { Length: > 0 and <= 48 } ||
            !await evidence.OwnsAsync(request.UploadId, userId.Value, "TeacherVerification", cancellationToken))
            return Results.BadRequest(new { error = "Uploaded evidence and evidence type are required." });
        if (await profiles.VerificationEvidence.AnyAsync(e => e.UploadId == request.UploadId, cancellationToken))
            return Results.Conflict(new { error = "Document was already attached." });
        var latest = await profiles.TeacherVerification.Where(v => v.TeacherId == teacher.TeacherId)
            .OrderByDescending(v => v.CreatedAt).ThenByDescending(v => v.VerificationId)
            .FirstOrDefaultAsync(cancellationToken);
        if (latest?.Status is "Submitted" or "Approved")
            return Results.Conflict(new { error = "The current application is already submitted or approved." });
        var draft = latest?.Status == "Draft" ? latest : new TeacherVerification
        {
            VerificationId = Guid.NewGuid(), TeacherId = teacher.TeacherId,
            Status = "Draft", CreatedAt = DateTime.UtcNow
        };
        if (draft != latest) profiles.TeacherVerification.Add(draft);
        draft.EvidenceRef = "evidence:" + request.UploadId.ToString("N");
        draft.EvidenceType = request.EvidenceType;
        profiles.VerificationEvidence.Add(new VerificationEvidence { EvidenceId = Guid.NewGuid(),
            TeacherVerificationId = draft.VerificationId, UploadId = request.UploadId,
            EvidenceType = request.EvidenceType, UploadedAt = DateTime.UtcNow });
        await profiles.SaveChangesAsync(cancellationToken);
        return Results.Ok(new { draft.VerificationId, request.UploadId });
    }

    private static async Task<IResult> Submit(ClaimsPrincipal principal,
        ProfilesDbContext profiles, CancellationToken cancellationToken)
    {
        var teacher = await TeacherSelfEndpoints.OwnProfile(principal, profiles, cancellationToken);
        if (teacher is null) return Results.NotFound();
        var draft = await profiles.TeacherVerification.Where(v => v.TeacherId == teacher.TeacherId && v.Status == "Draft")
            .OrderByDescending(v => v.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        if (draft is null) return Results.Conflict(new { error = "Upload verification evidence first." });
        if (!await profiles.VerificationEvidence.AnyAsync(e => e.TeacherVerificationId == draft.VerificationId,
                cancellationToken)) return Results.Conflict(new { error = "Verification evidence is missing." });
        if (await profiles.TeacherVerification.AnyAsync(v => v.TeacherId == teacher.TeacherId &&
                v.Status == "Submitted", cancellationToken))
            return Results.Conflict(new { error = "An application is already pending review." });
        draft.Status = "Submitted";
        draft.SubmittedAt = DateTime.UtcNow;
        await profiles.SaveChangesAsync(cancellationToken);
        return Results.Accepted($"/api/v1/teachers/me/verification", new { draft.VerificationId });
    }

    private static async Task<IResult> Resubmit(ClaimsPrincipal principal,
        ProfilesDbContext profiles, CancellationToken cancellationToken)
    {
        var teacher = await TeacherSelfEndpoints.OwnProfile(principal, profiles, cancellationToken);
        if (teacher is null) return Results.NotFound();
        var review = await profiles.TeacherVerification.Where(v => v.TeacherId == teacher.TeacherId &&
                (v.Status == "NeedsInfo" || v.Status == "Rejected"))
            .OrderByDescending(v => v.ReviewedAt).FirstOrDefaultAsync(cancellationToken);
        if (review is null) return Results.Conflict(new { error = "No reviewed application is awaiting resubmission." });
        var draft = await profiles.TeacherVerification.Where(v => v.TeacherId == teacher.TeacherId &&
                v.Status == "Draft" && v.CreatedAt > review.ReviewedAt)
            .OrderByDescending(v => v.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        if (draft is null || !await profiles.VerificationEvidence.AnyAsync(e =>
                e.TeacherVerificationId == draft.VerificationId, cancellationToken))
            return Results.Conflict(new { error = "Upload corrected evidence first." });
        draft.Status = "Submitted";
        draft.SubmittedAt = DateTime.UtcNow;
        await profiles.SaveChangesAsync(cancellationToken);
        return Results.Accepted($"/api/v1/teachers/me/verification", new { draft.VerificationId });
    }

    public sealed record RequestTeachingSubject(Guid SubjectId, string? MediumCode, Guid EvidenceUploadId);
    public sealed record CompleteVerificationUpload(Guid UploadId, string? EvidenceType);
}
