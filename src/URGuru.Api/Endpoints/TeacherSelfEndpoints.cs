using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using URGuru.Modules.Profiles.Domain.Entities;
using URGuru.Modules.Profiles.Infrastructure.Persistence;

namespace URGuru.Api.Endpoints;

public static class TeacherSelfEndpoints
{
    public static IEndpointRouteBuilder MapTeacherSelfEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/teachers/me").WithTags("Teacher profile").RequireAuthorization("Teacher");
        group.MapGet("", GetProfile).WithName("PRO-007");
        group.MapPatch("", UpdateProfile).WithName("PRO-008");
        group.MapGet("/subjects", GetSubjects).WithName("PRO-009");
        group.MapDelete("/subjects/{teacherSubjectId:guid}", WithdrawSubject).WithName("PRO-011");
        group.MapGet("/verification", GetVerification).WithName("PRO-012");
        return app;
    }

    internal static async Task<TeacherProfile?> OwnProfile(ClaimsPrincipal principal,
        ProfilesDbContext profiles, CancellationToken cancellationToken)
    {
        var value = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        return Guid.TryParse(value, out var userId)
            ? await profiles.TeacherProfile.SingleOrDefaultAsync(t => t.UserId == userId, cancellationToken)
            : null;
    }

    private static async Task<IResult> GetProfile(ClaimsPrincipal user, ProfilesDbContext profiles,
        CancellationToken cancellationToken)
    {
        var teacher = await OwnProfile(user, profiles, cancellationToken);
        return teacher is null ? Results.NotFound() : Results.Ok(ToResponse(teacher));
    }

    private static async Task<IResult> UpdateProfile(ClaimsPrincipal user, UpdateTeacherRequest request,
        ProfilesDbContext profiles, CancellationToken cancellationToken)
    {
        var teacher = await OwnProfile(user, profiles, cancellationToken);
        if (teacher is null) return Results.NotFound();
        if (request.PublicName is { Length: > 150 } || request.Headline is { Length: > 200 } ||
            request.Bio is { Length: > 10000 } || request.TeachingExperienceYears is < 0 or > 80)
            return Results.BadRequest(new { error = "Invalid teacher profile fields." });
        if (request.PublicName is not null) teacher.PublicName = request.PublicName.Trim();
        if (request.Headline is not null) teacher.Headline = request.Headline.Trim();
        if (request.Bio is not null) teacher.Bio = request.Bio.Trim();
        if (request.TeachingExperienceYears.HasValue)
            teacher.TeachingExperienceYears = request.TeachingExperienceYears;
        teacher.UpdatedAt = DateTime.UtcNow;
        await profiles.SaveChangesAsync(cancellationToken);
        return Results.Ok(ToResponse(teacher));
    }

    private static async Task<IResult> GetSubjects(ClaimsPrincipal user, ProfilesDbContext profiles,
        CancellationToken cancellationToken)
    {
        var teacher = await OwnProfile(user, profiles, cancellationToken);
        if (teacher is null) return Results.NotFound();
        var subjects = await profiles.TeacherSubject.AsNoTracking()
            .Where(s => s.TeacherId == teacher.TeacherId)
            .OrderBy(s => s.MediumCode)
            .Select(s => new { s.TeacherSubjectId, s.SubjectId, s.MediumCode, s.ApprovalStatus, s.VerifiedAt })
            .ToArrayAsync(cancellationToken);
        return Results.Ok(subjects);
    }

    private static async Task<IResult> WithdrawSubject(Guid teacherSubjectId, ClaimsPrincipal user,
        ProfilesDbContext profiles, CancellationToken cancellationToken)
    {
        var teacher = await OwnProfile(user, profiles, cancellationToken);
        if (teacher is null) return Results.NotFound();
        var subject = await profiles.TeacherSubject.SingleOrDefaultAsync(s =>
            s.TeacherSubjectId == teacherSubjectId && s.TeacherId == teacher.TeacherId, cancellationToken);
        if (subject is null) return Results.NotFound();
        if (subject.ApprovalStatus == "Approved")
            return Results.Conflict(new { error = "Approved subjects require an administrative review to withdraw." });
        if (subject.ApprovalStatus == "Withdrawn") return Results.NoContent();
        subject.ApprovalStatus = "Withdrawn";
        await profiles.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> GetVerification(ClaimsPrincipal user, ProfilesDbContext profiles,
        CancellationToken cancellationToken)
    {
        var teacher = await OwnProfile(user, profiles, cancellationToken);
        if (teacher is null) return Results.NotFound();
        var latest = await profiles.TeacherVerification.AsNoTracking()
            .Where(v => v.TeacherId == teacher.TeacherId)
            .OrderByDescending(v => v.CreatedAt).ThenByDescending(v => v.VerificationId)
            .Select(v => new { v.VerificationId, v.Status, v.EvidenceType, v.SubmittedAt,
                v.ReviewedAt, v.ExpiresAt, HasEvidence = v.EvidenceRef != null })
            .FirstOrDefaultAsync(cancellationToken);
        return Results.Ok(new { teacher.TeacherId, teacher.ApprovalStatus, latest });
    }

    private static TeacherProfileResponse ToResponse(TeacherProfile teacher) => new(
        teacher.TeacherId, teacher.PublicName, teacher.Headline, teacher.Bio,
        teacher.TeachingExperienceYears, teacher.PublicProfilePhotoRef, teacher.ApprovalStatus);

    public sealed record TeacherProfileResponse(Guid TeacherId, string? PublicName, string? Headline,
        string? Bio, short? TeachingExperienceYears, string? PublicProfilePhotoRef, string? ApprovalStatus);
    public sealed record UpdateTeacherRequest(string? PublicName, string? Headline,
        string? Bio, short? TeachingExperienceYears);
}
