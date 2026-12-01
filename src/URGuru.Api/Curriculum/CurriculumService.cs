using System.Data;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Core;
using URGuru.Modules.Catalog.Domain;
using URGuru.Modules.Classes.Domain;

namespace URGuru.Api.Curriculum;

public sealed class CurriculumService(URGuruDbContext db, IClock clock)
{
    private static bool ValidAcademic(int grade, string? medium) =>
        grade is 12 or 13 && medium is "Tamil" or "Sinhala" or "English";

    private Task<bool> SupportedStream(Guid id, CancellationToken ct) => db.Streams.AnyAsync(
        s => s.Id == id && s.IsActive && (s.Code == "BIO" || s.Code == "MATHS"), ct);

    public async Task<IResult> Streams(CancellationToken ct) => Results.Ok(await db.Streams.AsNoTracking()
        .Where(s => s.IsActive && (s.Code == "BIO" || s.Code == "MATHS"))
        .OrderBy(s => s.Code).Select(s => new StreamResponse(s.Id, s.Code, s.Name, s.Description)).ToArrayAsync(ct));

    public async Task<IResult> Subjects(Guid streamId, int grade, string medium, CancellationToken ct)
    {
        if (!ValidAcademic(grade, medium) || streamId == Guid.Empty)
            return Invalid("A supported stream, grade (12/13) and medium (Tamil/Sinhala/English) are required.");
        if (!await SupportedStream(streamId, ct)) return Results.NotFound();
        return Results.Ok(await db.StreamSubjects.AsNoTracking()
            .Where(s => s.StreamId == streamId && s.Subject.IsActive && s.Subject.SyllabusVersions.Any(v => v.IsCurrent))
            .OrderBy(s => s.Subject.Code)
            .Select(s => new SubjectResponse(s.SubjectId, s.Subject.Code, s.Subject.Name, s.IsMandatory)).ToArrayAsync(ct));
    }

    public async Task<IResult> Syllabuses(Guid subjectId, CancellationToken ct)
    {
        if (subjectId == Guid.Empty) return Invalid("A subjectId is required.");
        if (!await db.Subjects.AnyAsync(s => s.Id == subjectId && s.IsActive &&
            s.StreamSubjects.Any(link => link.Stream.IsActive && (link.Stream.Code == "BIO" || link.Stream.Code == "MATHS")), ct))
            return Results.NotFound();
        return Results.Ok(await db.SyllabusVersions.AsNoTracking().Where(s => s.SubjectId == subjectId)
            .OrderByDescending(s => s.EffectiveYear).ThenBy(s => s.VersionName).ThenBy(s => s.Id)
            .Select(s => new SyllabusResponse(s.Id, s.SubjectId, s.VersionName, s.EffectiveYear, s.IsCurrent)).ToArrayAsync(ct));
    }

    public async Task<IResult> Topics(Guid subjectId, Guid syllabusVersionId, CancellationToken ct)
    {
        if (subjectId == Guid.Empty || syllabusVersionId == Guid.Empty) return Invalid("Both subjectId and syllabusVersionId are required.");
        if (!await db.SyllabusVersions.AnyAsync(s => s.Id == syllabusVersionId && s.SubjectId == subjectId && s.Subject.IsActive &&
            s.Subject.StreamSubjects.Any(link => link.Stream.IsActive && (link.Stream.Code == "BIO" || link.Stream.Code == "MATHS")), ct))
            return Results.NotFound();
        return Results.Ok(await db.Topics.AsNoTracking().Where(t => t.SyllabusVersionId == syllabusVersionId)
            .OrderBy(t => t.UnitNumber).ThenBy(t => t.OrderIndex).ThenBy(t => t.Id)
            .Select(t => new TopicResponse(t.Id, t.SyllabusVersionId, t.UnitNumber, t.Name, t.OrderIndex)).ToArrayAsync(ct));
    }

    public async Task<IResult> UpdateAcademicProfile(ClaimsPrincipal principal, AcademicProfileRequest request, CancellationToken ct)
    {
        if (!Guid.TryParse(principal.FindFirstValue("sub"), out var userId)) return Results.Unauthorized();
        if (!ValidAcademic(request.Grade, request.Medium) || request.StreamId == Guid.Empty ||
            request.SubjectIds is not { Length: > 0 } || request.SubjectIds.Any(id => id == Guid.Empty) ||
            request.SubjectIds.Distinct().Count() != request.SubjectIds.Length)
            return Invalid("Supply grade, supported medium, streamId and at least one distinct eligible subjectId.");

        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        // Serialize this endpoint's concurrent replacements before reading existing selections.
        var profiles = db.Database.IsSqlServer()
            ? db.StudentProfiles.FromSqlInterpolated($"SELECT * FROM [profiles].[StudentProfiles] WITH (UPDLOCK, HOLDLOCK) WHERE [UserId] = {userId}")
            : db is MySqlURGuruDbContext
                ? db.StudentProfiles.FromSqlInterpolated($"SELECT * FROM `profiles_StudentProfiles` WHERE `UserId` = {userId} FOR UPDATE")
                : db.StudentProfiles.Where(p => p.UserId == userId);
        var profile = await profiles.SingleOrDefaultAsync(ct);
        if (profile is null) return Results.NotFound();
        if (!await SupportedStream(request.StreamId, ct)) return Invalid("Unsupported or inactive stream.");
        var eligible = await db.StreamSubjects.Where(s => s.StreamId == request.StreamId && s.Subject.IsActive &&
            s.Subject.SyllabusVersions.Any(v => v.IsCurrent)).Select(s => s.SubjectId).ToArrayAsync(ct);
        if (request.SubjectIds.Any(id => !eligible.Contains(id)))
            return Invalid("Each subject must be active, belong to the stream and have a current syllabus.");

        var existing = await db.StudentSubjects.Where(s => s.StudentProfileId == profile.Id).ToListAsync(ct);
        var changed = profile.Grade != request.Grade || profile.Medium != request.Medium || profile.StreamId != request.StreamId ||
            !existing.Select(s => s.SubjectId).ToHashSet().SetEquals(request.SubjectIds);
        if (changed && await db.Enrollments.AnyAsync(e => e.StudentId == profile.Id && e.Status == EnrollmentStatus.Active, ct))
            return Results.Conflict(new { error = "Academic selections cannot change while active class enrollments exist." });

        if (changed)
        {
            db.StudentSubjects.RemoveRange(existing.Where(s => !request.SubjectIds.Contains(s.SubjectId)));
            foreach (var id in request.SubjectIds.Where(id => existing.All(s => s.SubjectId != id)))
                db.StudentSubjects.Add(new StudentSubject { Id = Guid.NewGuid(), StudentProfileId = profile.Id,
                    SubjectId = id, EnrolledAtUtc = clock.UtcNow });
            profile.Grade = request.Grade;
            profile.Medium = request.Medium!;
            profile.StreamId = request.StreamId;
            profile.UpdatedAtUtc = clock.UtcNow;
            await db.SaveChangesAsync(ct);
        }
        if (tx is not null) await tx.CommitAsync(ct);
        return Results.Ok(new AcademicProfileResponse(profile.Grade, profile.Medium, profile.StreamId,
            request.SubjectIds.Order().ToArray(), profile.UpdatedAtUtc));
    }

    private static IResult Invalid(string error) => Results.BadRequest(new { error });
}
