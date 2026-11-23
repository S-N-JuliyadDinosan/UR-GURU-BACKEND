using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using URGuru.Modules.Catalog.Infrastructure.Persistence;
using URGuru.Modules.Profiles.Domain.Entities;
using URGuru.Modules.Profiles.Infrastructure.Persistence;

namespace URGuru.Api.Endpoints;

public static class LearningPreferencesEndpoints
{
    public static IEndpointRouteBuilder MapLearningPreferencesEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/students/me/learning-preferences")
            .WithTags("Student profile").RequireAuthorization("Student");
        group.MapGet("", Get).WithName("PRO-005");
        group.MapPut("", Put).WithName("PRO-006");
        return app;
    }

    private static async Task<IResult> Get(ClaimsPrincipal principal, ProfilesDbContext profiles,
        CancellationToken cancellationToken)
    {
        var profile = await StudentProfileEndpoints.OwnProfile(principal, profiles, cancellationToken);
        if (profile is null) return Results.NotFound();
        var preference = await profiles.StudentLearningPreference.AsNoTracking()
            .SingleOrDefaultAsync(p => p.StudentId == profile.StudentId, cancellationToken);
        var subjects = await profiles.StudentSubject.AsNoTracking()
            .Where(s => s.StudentId == profile.StudentId && s.Status == "Selected" && s.SubjectId.HasValue)
            .Select(s => s.SubjectId!.Value).ToArrayAsync(cancellationToken);
        return Results.Ok(new { preferredMediumCode = preference?.PreferredMediumCode ?? profile.MediumCode,
            notificationEnabled = preference?.NotificationEnabled ?? true,
            studyReminderEnabled = preference?.StudyReminderEnabled ?? false,
            subjectIds = subjects });
    }

    private static async Task<IResult> Put(ClaimsPrincipal principal, LearningPreferencesRequest request,
        ProfilesDbContext profiles, CatalogDbContext catalog, CancellationToken cancellationToken)
    {
        var profile = await StudentProfileEndpoints.OwnProfile(principal, profiles, cancellationToken);
        if (profile is null) return Results.NotFound();
        if (request.PreferredMediumCode is not { Length: > 0 and <= 8 })
            return Results.BadRequest(new { error = "A valid preferred medium is required." });
        if (request.SubjectIds is not null && request.AcademicYear is null)
            return Results.BadRequest(new { error = "Academic year is required when changing subjects." });

        await using var transaction = profiles.Database.IsRelational()
            ? await profiles.Database.BeginTransactionAsync(cancellationToken) : null;
        if (request.SubjectIds is not null)
        {
            var result = await StudentProfileEndpoints.SetSubjects(principal,
                new StudentProfileEndpoints.SetStudentSubjectsRequest(request.SubjectIds, request.AcademicYear!.Value),
                profiles, catalog, cancellationToken);
            if (result is not IStatusCodeHttpResult { StatusCode: 204 }) return result;
        }
        var preference = await profiles.StudentLearningPreference.SingleOrDefaultAsync(p =>
            p.StudentId == profile.StudentId, cancellationToken);
        if (preference is null)
        {
            preference = new StudentLearningPreference { StudentId = profile.StudentId };
            profiles.StudentLearningPreference.Add(preference);
        }
        preference.PreferredMediumCode = request.PreferredMediumCode.Trim();
        preference.NotificationEnabled = request.NotificationEnabled;
        preference.StudyReminderEnabled = request.StudyReminderEnabled;
        preference.UpdatedAt = DateTime.UtcNow;
        await profiles.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return Results.NoContent();
    }

    public sealed record LearningPreferencesRequest(string? PreferredMediumCode,
        bool NotificationEnabled, bool StudyReminderEnabled, Guid[]? SubjectIds, short? AcademicYear);
}
