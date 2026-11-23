using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using URGuru.Modules.Catalog.Infrastructure.Persistence;
using URGuru.Modules.Profiles.Domain.Entities;
using URGuru.Modules.Profiles.Infrastructure.Persistence;

namespace URGuru.Api.Endpoints;

public static class StudentProfileEndpoints
{
    public static IEndpointRouteBuilder MapStudentProfileEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/students/me").WithTags("Student profile").RequireAuthorization("Student");
        group.MapGet("", GetProfile).WithName("PRO-001");
        group.MapPatch("", UpdateProfile).WithName("PRO-002");
        group.MapGet("/subjects", GetSubjects).WithName("PRO-003");
        group.MapPut("/subjects", SetSubjects).WithName("PRO-004");
        return app;
    }

    private static Guid? CurrentUserId(ClaimsPrincipal principal)
    {
        var value = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        return Guid.TryParse(value, out var id) ? id : null;
    }

    internal static async Task<StudentProfile?> OwnProfile(ClaimsPrincipal principal,
        ProfilesDbContext profiles, CancellationToken cancellationToken)
    {
        var userId = CurrentUserId(principal);
        return userId.HasValue
            ? await profiles.StudentProfile.SingleOrDefaultAsync(s => s.UserId == userId, cancellationToken)
            : null;
    }

    private static async Task<IResult> GetProfile(ClaimsPrincipal user, ProfilesDbContext profiles,
        CancellationToken cancellationToken)
    {
        var profile = await OwnProfile(user, profiles, cancellationToken);
        return profile is null ? Results.NotFound() : Results.Ok(ToResponse(profile));
    }

    private static async Task<IResult> UpdateProfile(ClaimsPrincipal user, UpdateStudentRequest request,
        ProfilesDbContext profiles, CatalogDbContext catalog, CancellationToken cancellationToken)
    {
        var profile = await OwnProfile(user, profiles, cancellationToken);
        if (profile is null) return Results.NotFound();
        if (request.Grade is < 1 or > 13 || request.ExpectedExamYear is < 2000 or > 2200 ||
            request.MediumCode is { Length: > 8 })
            return Results.BadRequest(new { error = "Invalid profile fields." });
        if (request.StreamId is Guid streamId)
        {
            if (!await catalog.Stream.AnyAsync(s => s.StreamId == streamId && s.IsActive == true, cancellationToken))
                return Results.BadRequest(new { error = "Unknown or inactive stream." });
            var selectedSubjectIds = await profiles.StudentSubject
                .Where(s => s.StudentId == profile.StudentId && s.Status == "Selected" && s.SubjectId.HasValue)
                .Select(s => s.SubjectId!.Value).ToArrayAsync(cancellationToken);
            if (selectedSubjectIds.Length > 0)
            {
                var allowedCount = await catalog.StreamSubject.CountAsync(s => s.StreamId == streamId &&
                    s.SubjectId.HasValue && selectedSubjectIds.Contains(s.SubjectId.Value), cancellationToken);
                if (allowedCount != selectedSubjectIds.Length)
                    return Results.Conflict(new { error = "Selected subjects are not valid for the new stream." });
            }
            profile.StreamId = streamId;
        }
        if (request.Grade.HasValue) profile.Grade = request.Grade;
        if (request.ExpectedExamYear.HasValue) profile.ExpectedExamYear = request.ExpectedExamYear;
        if (request.MediumCode is not null) profile.MediumCode = request.MediumCode.Trim();
        profile.UpdatedAt = DateTime.UtcNow;
        await profiles.SaveChangesAsync(cancellationToken);
        return Results.Ok(ToResponse(profile));
    }

    private static async Task<IResult> GetSubjects(ClaimsPrincipal user, ProfilesDbContext profiles,
        CancellationToken cancellationToken)
    {
        var profile = await OwnProfile(user, profiles, cancellationToken);
        if (profile is null) return Results.NotFound();
        var subjects = await profiles.StudentSubject.AsNoTracking()
            .Where(s => s.StudentId == profile.StudentId && s.Status == "Selected")
            .OrderBy(s => s.SelectedAt)
            .Select(s => new { s.StudentSubjectId, s.SubjectId, s.AcademicYear, s.SelectedAt })
            .ToArrayAsync(cancellationToken);
        return Results.Ok(subjects);
    }

    internal static async Task<IResult> SetSubjects(ClaimsPrincipal user, SetStudentSubjectsRequest request,
        ProfilesDbContext profiles, CatalogDbContext catalog, CancellationToken cancellationToken)
    {
        var profile = await OwnProfile(user, profiles, cancellationToken);
        if (profile is null) return Results.NotFound();
        if (profile.StreamId is not Guid streamId)
            return Results.Conflict(new { error = "Select a stream before choosing subjects." });
        if (request.SubjectIds is null || request.SubjectIds.Length is < 1 or > 3 ||
            request.SubjectIds.Distinct().Count() != request.SubjectIds.Length || request.AcademicYear is < 2000 or > 2200)
            return Results.BadRequest(new { error = "Choose one to three distinct subjects and a valid academic year." });

        var validSubjectIds = await (from relation in catalog.StreamSubject.AsNoTracking()
                                     join subject in catalog.Subject.AsNoTracking() on relation.SubjectId equals subject.SubjectId
                                     where relation.StreamId == streamId && subject.IsActive == true &&
                                           request.SubjectIds.Contains(subject.SubjectId)
                                     select subject.SubjectId).Distinct().ToArrayAsync(cancellationToken);
        if (validSubjectIds.Length != request.SubjectIds.Length)
            return Results.BadRequest(new { error = "One or more subjects are not active for this stream." });
        var currentSyllabusIds = await catalog.SyllabusVersion.AsNoTracking()
            .Where(s => s.SubjectId.HasValue && validSubjectIds.Contains(s.SubjectId.Value) && s.IsCurrent == true)
            .Select(s => s.SubjectId!.Value).Distinct().ToArrayAsync(cancellationToken);
        if (currentSyllabusIds.Length != request.SubjectIds.Length)
            return Results.BadRequest(new { error = "A selected subject has no current syllabus." });

        var existing = await profiles.StudentSubject.Where(s => s.StudentId == profile.StudentId)
            .ToArrayAsync(cancellationToken);
        var now = DateTime.UtcNow;
        foreach (var selection in existing.Where(s => s.Status == "Selected" &&
                     (!s.SubjectId.HasValue || !request.SubjectIds.Contains(s.SubjectId.Value))))
            selection.Status = "Removed";
        foreach (var subjectId in request.SubjectIds)
        {
            var selection = existing.FirstOrDefault(s => s.SubjectId == subjectId && s.Status == "Selected")
                ?? existing.FirstOrDefault(s => s.SubjectId == subjectId);
            if (selection is null)
            {
                selection = new StudentSubject { StudentSubjectId = Guid.NewGuid(), StudentId = profile.StudentId,
                    SubjectId = subjectId, CreatedAt = now };
                profiles.StudentSubject.Add(selection);
            }
            selection.AcademicYear = request.AcademicYear;
            selection.SelectedAt = now;
            selection.Status = "Selected";
        }
        await profiles.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static StudentProfileResponse ToResponse(StudentProfile profile) =>
        new(profile.StudentId, profile.Grade, profile.StreamId, profile.MediumCode,
            profile.ExpectedExamYear, profile.ProfileStatus);

    public sealed record StudentProfileResponse(Guid StudentId, short? Grade, Guid? StreamId,
        string? MediumCode, short? ExpectedExamYear, string? ProfileStatus);
    public sealed record UpdateStudentRequest(short? Grade, Guid? StreamId, string? MediumCode, short? ExpectedExamYear);
    public sealed record SetStudentSubjectsRequest(Guid[] SubjectIds, short AcademicYear);
}
