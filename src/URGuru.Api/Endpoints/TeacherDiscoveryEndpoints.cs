using Microsoft.EntityFrameworkCore;
using URGuru.Modules.Classes.Infrastructure.Persistence;
using URGuru.Modules.Identity.Infrastructure.Persistence;
using URGuru.Modules.Profiles.Infrastructure.Persistence;

namespace URGuru.Api.Endpoints;

public static class TeacherDiscoveryEndpoints
{
    public static IEndpointRouteBuilder MapTeacherDiscoveryEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/teachers").WithTags("Teacher discovery");

        group.MapGet("/", Search).WithName("PRO-017").WithSummary("Search approved teachers");
        group.MapGet("/{teacherId:guid}", GetTeacher).WithName("PRO-018").WithSummary("Get public teacher profile");
        group.MapGet("/{teacherId:guid}/subjects", GetSubjects).WithName("PRO-019").WithSummary("Get approved teaching subjects");
        group.MapGet("/{teacherId:guid}/classes", GetClasses).WithName("PRO-020").WithSummary("Get published teacher classes");
        group.MapGet("/{teacherId:guid}/availability", GetAvailability).WithName("PRO-021").WithSummary("Get published class schedule and trial availability");
        return app;
    }

    private static async Task<IResult> Search(
        ProfilesDbContext profiles, IdentityDbContext identity, ClassesDbContext classes,
        Guid? subjectId, string? mediumCode, decimal? maxFee, byte? weekday,
        int page = 1, int pageSize = 20, CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 50 || maxFee < 0 || weekday > 6)
            return Results.BadRequest(new { error = "Invalid search parameters." });

        var query = profiles.TeacherProfile.AsNoTracking()
            .Where(t => t.ApprovalStatus == "Approved");
        if (subjectId.HasValue || !string.IsNullOrWhiteSpace(mediumCode))
        {
            var approvedSubjects = profiles.TeacherSubject.AsNoTracking()
                .Where(s => s.ApprovalStatus == "Approved");
            if (subjectId.HasValue) approvedSubjects = approvedSubjects.Where(s => s.SubjectId == subjectId);
            if (!string.IsNullOrWhiteSpace(mediumCode)) approvedSubjects = approvedSubjects.Where(s => s.MediumCode == mediumCode);
            var teacherIds = await approvedSubjects.Where(s => s.TeacherId.HasValue)
                .Select(s => s.TeacherId!.Value).Distinct().ToArrayAsync(cancellationToken);
            query = query.Where(t => teacherIds.Contains(t.TeacherId));
        }

        if (maxFee.HasValue || weekday.HasValue)
        {
            var published = classes.ClassOffering.AsNoTracking().Where(c => c.Status == "Published");
            var batches = classes.ClassBatch.AsNoTracking().Where(b => b.Status == "Published" || b.Status == "Open");
            if (maxFee.HasValue) batches = batches.Where(b => b.PriceAmount <= maxFee);
            if (weekday.HasValue)
            {
                var matchingBatches = await classes.ClassSchedule.AsNoTracking()
                    .Where(s => s.IsActive == true && s.Weekday == weekday)
                    .Select(s => s.BatchId).ToArrayAsync(cancellationToken);
                batches = batches.Where(b => matchingBatches.Contains(b.BatchId));
            }
            var eligibleIds = await (from offering in published
                                     join batch in batches on offering.ClassId equals batch.ClassId
                                     where offering.TeacherId.HasValue
                                     select offering.TeacherId!.Value).Distinct().ToArrayAsync(cancellationToken);
            query = query.Where(t => eligibleIds.Contains(t.TeacherId));
        }

        var activeUserIds = await identity.UserAccount.AsNoTracking()
            .Where(u => u.AccountStatus == "Active")
            .Select(u => u.UserId).ToArrayAsync(cancellationToken);
        query = query.Where(t => t.UserId.HasValue && activeUserIds.Contains(t.UserId.Value));
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(t => t.PublicName).ThenBy(t => t.TeacherId)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(t => new PublicTeacher(t.TeacherId, t.PublicName, t.Headline,
                t.Bio, t.TeachingExperienceYears, t.PublicProfilePhotoRef))
            .ToArrayAsync(cancellationToken);
        return Results.Ok(new { items, total, page, pageSize });
    }

    private static async Task<IResult> GetTeacher(Guid teacherId, ProfilesDbContext profiles,
        IdentityDbContext identity, CancellationToken cancellationToken)
    {
        var teacher = await VisibleTeacher(teacherId, profiles, identity, cancellationToken);
        return teacher is null ? Results.NotFound() : Results.Ok(teacher);
    }

    private static async Task<IResult> GetSubjects(Guid teacherId, ProfilesDbContext profiles,
        IdentityDbContext identity, CancellationToken cancellationToken)
    {
        if (await VisibleTeacher(teacherId, profiles, identity, cancellationToken) is null) return Results.NotFound();
        var subjects = await profiles.TeacherSubject.AsNoTracking()
            .Where(s => s.TeacherId == teacherId && s.ApprovalStatus == "Approved")
            .Select(s => new { s.SubjectId, s.MediumCode }).ToArrayAsync(cancellationToken);
        return Results.Ok(subjects);
    }

    private static async Task<IResult> GetClasses(Guid teacherId, ProfilesDbContext profiles,
        IdentityDbContext identity, ClassesDbContext classes, CancellationToken cancellationToken)
    {
        if (await VisibleTeacher(teacherId, profiles, identity, cancellationToken) is null) return Results.NotFound();
        var offerings = await classes.ClassOffering.AsNoTracking()
            .Where(c => c.TeacherId == teacherId && c.Status == "Published")
            .OrderBy(c => c.Title)
            .Select(c => new { c.ClassId, c.SubjectId, c.MediumCode, c.Title, c.TrialAvailable, c.PublishedAt })
            .ToArrayAsync(cancellationToken);
        return Results.Ok(offerings);
    }

    private static async Task<IResult> GetAvailability(Guid teacherId, ProfilesDbContext profiles,
        IdentityDbContext identity, ClassesDbContext classes, CancellationToken cancellationToken)
    {
        if (await VisibleTeacher(teacherId, profiles, identity, cancellationToken) is null) return Results.NotFound();
        var schedule = await (from offering in classes.ClassOffering.AsNoTracking()
                              join batch in classes.ClassBatch.AsNoTracking() on offering.ClassId equals batch.ClassId
                              join slot in classes.ClassSchedule.AsNoTracking() on batch.BatchId equals slot.BatchId
                              where offering.TeacherId == teacherId && offering.Status == "Published" &&
                                    slot.IsActive == true && (batch.Status == "Published" || batch.Status == "Open")
                              select new { offering.ClassId, batch.BatchId, slot.Weekday, slot.LocalStart,
                                  slot.LocalEnd, slot.Timezone, slot.EffectiveFromDate, slot.EffectiveToDate,
                                  offering.TrialAvailable, batch.TrialCapacity })
            .ToArrayAsync(cancellationToken);
        return Results.Ok(schedule);
    }

    private static async Task<PublicTeacher?> VisibleTeacher(Guid teacherId, ProfilesDbContext profiles,
        IdentityDbContext identity, CancellationToken cancellationToken)
    {
        var teacher = await profiles.TeacherProfile.AsNoTracking()
            .Where(t => t.TeacherId == teacherId && t.ApprovalStatus == "Approved")
            .Select(t => new { t.TeacherId, t.UserId, t.PublicName, t.Headline, t.Bio,
                t.TeachingExperienceYears, t.PublicProfilePhotoRef })
            .SingleOrDefaultAsync(cancellationToken);
        if (teacher?.UserId is not Guid userId ||
            !await identity.UserAccount.AsNoTracking().AnyAsync(u => u.UserId == userId && u.AccountStatus == "Active", cancellationToken))
            return null;
        return new PublicTeacher(teacher.TeacherId, teacher.PublicName, teacher.Headline,
            teacher.Bio, teacher.TeachingExperienceYears, teacher.PublicProfilePhotoRef);
    }

    public sealed record PublicTeacher(Guid TeacherId, string? PublicName, string? Headline,
        string? Bio, short? TeachingExperienceYears, string? PublicProfilePhotoRef);
}
