using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Common;
using URGuru.Api.LiveSessions;
using URGuru.Api.Payments;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Security;
using URGuru.Modules.Catalog.Domain;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Admin;

public sealed record CatalogSubjectRow(Guid Id, string Code, string Name, bool IsActive, IReadOnlyList<Guid> StreamIds,
    IReadOnlyList<string> StreamNames, int Classes, int Students);
public sealed record SaveSubjectRequest(string? Code, string? Name, IReadOnlyList<Guid>? StreamIds, bool? IsActive, string? Reason);
public sealed record AdminCreateClassRequest(Guid TeacherProfileId, string Title, string? Description, int Grade, string Medium,
    IReadOnlyList<Guid> SubjectIds);
public sealed record AdminBatchScheduleRequest(
    [property: System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
    DayOfWeek DayOfWeek, TimeOnly StartTime, TimeOnly EndTime);
public sealed record AdminCreateBatchRequest(string BatchName, int Capacity, DateOnly StartsOn, DateOnly EndsOn,
    IReadOnlyList<AdminBatchScheduleRequest> Schedules);
public sealed record CreatedResponse(Guid Id, string? Code, string Message);

/// <summary>
/// Admin content creation (A4): subject catalogue, courses for an approved tutor, batches with weekly schedules, and
/// live sessions for a tutor's batch. The tutor always teaches; pricing stays the platform hourly rate.
/// </summary>
public static partial class AdminCatalogEndpoints
{
    private static readonly string[] Mediums = ["Tamil", "Sinhala", "English"];

    [GeneratedRegex(@"\A[A-Z][A-Z0-9_]{1,19}\z")]
    private static partial Regex CodePattern();

    public static IEndpointRouteBuilder MapAdminCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/v1/admin").WithTags("Admin Catalog").NoStore()
            .RequireAuthorization(AuthorizationPolicies.AdminOnly);
        admin.MapGet("/catalog/subject-list", SubjectList).Produces<IReadOnlyList<CatalogSubjectRow>>(200)
            .WithSummary("Subject catalogue with streams and usage (including inactive)");
        admin.MapPost("/catalog/subjects", CreateSubject).Produces<CreatedResponse>(201).ProducesProblem(400).ProducesProblem(409)
            .WithSummary("Add a subject to the catalogue")
            .WithDescription("Creates the subject, links it to streams and adds a current syllabus version so classes can use it.");
        admin.MapPatch("/catalog/subjects/{subjectId:guid}", UpdateSubject).Produces<CatalogSubjectRow>(200).ProducesProblem(400)
            .ProducesProblem(404).ProducesProblem(409).WithSummary("Rename, re-link or (de)activate a subject");
        admin.MapPost("/classes", CreateClass).Produces<CreatedResponse>(201).ProducesProblem(400).ProducesProblem(404)
            .WithSummary("Create a course for an approved tutor").WithDescription("Created as Draft; publish it from the course panel.");
        admin.MapPost("/classes/{classId:guid}/batches", CreateBatch).Produces<CreatedResponse>(201).ProducesProblem(400)
            .ProducesProblem(404).ProducesProblem(409).WithSummary("Add a batch with a weekly schedule to a course")
            .WithDescription("Created as Draft; use 'Schedule batch' to open it for enrolment.");
        admin.MapPost("/batches/{batchId:guid}/sessions", CreateSession).Produces<LiveSessionResponse>(201).ProducesProblem(400)
            .ProducesProblem(404).ProducesProblem(409).WithSummary("Schedule a live session for a tutor's batch")
            .WithDescription("The batch's tutor hosts the session; enrolled students are notified.");
        return app;
    }

    private static async Task<List<CatalogSubjectRow>> Rows(URGuruDbContext db, Guid? only, CancellationToken ct)
    {
        var subjects = await db.Subjects.AsNoTracking().Where(s => only == null || s.Id == only)
            .Select(s => new
            {
                s.Id, s.Code, s.Name, s.IsActive,
                Streams = s.StreamSubjects.Select(l => new { l.StreamId, l.Stream.Name }).ToList(),
                Classes = db.ClassSubjects.Count(cs => cs.SubjectId == s.Id),
                Students = db.StudentSubjects.Count(x => x.SubjectId == s.Id)
            }).ToListAsync(ct);
        return subjects.OrderBy(s => s.Name).Select(s => new CatalogSubjectRow(s.Id, s.Code, s.Name, s.IsActive,
            s.Streams.Select(x => x.StreamId).ToList(), s.Streams.Select(x => x.Name).OrderBy(x => x).ToList(), s.Classes, s.Students)).ToList();
    }

    private static async Task<IResult> SubjectList(URGuruDbContext db, CancellationToken ct) => Results.Ok(await Rows(db, null, ct));

    private static async Task<string?> ValidateStreamsAsync(URGuruDbContext db, IReadOnlyList<Guid>? streamIds, CancellationToken ct)
    {
        if (streamIds is null || streamIds.Count == 0) return "Link the subject to at least one stream.";
        if (streamIds.Distinct().Count() != streamIds.Count) return "Streams must be distinct.";
        return await db.Streams.CountAsync(s => streamIds.Contains(s.Id) && s.IsActive, ct) == streamIds.Count
            ? null : "Unknown or inactive stream.";
    }

    private static async Task<IResult> CreateSubject(SaveSubjectRequest request, ClaimsPrincipal principal, URGuruDbContext db,
        TimeProvider time, CancellationToken ct)
    {
        var code = request.Code?.Trim().ToUpperInvariant() ?? "";
        var name = ApiCommon.Clean(request.Name);
        if (!CodePattern().IsMatch(code) || name is null || name.Length > 100)
            return ApiCommon.Problem(400, "Invalid subject", "Code: 2–20 capital letters/digits (e.g. ICT). Name: max 100 characters.");
        if (await ValidateStreamsAsync(db, request.StreamIds, ct) is { } bad) return ApiCommon.Problem(400, "Invalid streams", bad);
        if (await db.Subjects.AnyAsync(s => s.Code == code || s.Name == name, ct))
            return ApiCommon.Problem(409, "Duplicate subject", "A subject with this code or name already exists.");
        var now = time.GetUtcNow();
        var subject = new Subject { Id = Guid.NewGuid(), Code = code, Name = name, IsActive = request.IsActive ?? true };
        db.Subjects.Add(subject);
        foreach (var streamId in request.StreamIds!)
            db.StreamSubjects.Add(new StreamSubject { StreamId = streamId, SubjectId = subject.Id, IsMandatory = false });
        db.SyllabusVersions.Add(new SyllabusVersion { Id = Guid.NewGuid(), SubjectId = subject.Id,
            VersionName = $"{now.Year} syllabus", EffectiveYear = now.Year, IsCurrent = true });
        db.Audit(principal.UserId(), "SubjectCreated", "Subject", subject.Id,
            ApiCommon.Clean(request.Reason) ?? $"Subject {code} – {name} added to the catalogue.",
            after: new { code, name, request.StreamIds }, at: now);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/admin/catalog/subjects/{subject.Id}", new CreatedResponse(subject.Id, code, $"{name} added."));
    }

    private static async Task<IResult> UpdateSubject(Guid subjectId, SaveSubjectRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        var reason = ApiCommon.Clean(request.Reason);
        if (reason is null || reason.Length is < 10 or > 500)
            return ApiCommon.Problem(400, "Reason required", "A reason of 10–500 characters is required.");
        var subject = await db.Subjects.Include(s => s.StreamSubjects).SingleOrDefaultAsync(s => s.Id == subjectId, ct);
        if (subject is null) return ApiCommon.NotFound("Subject");
        var before = new { subject.Name, subject.IsActive, Streams = subject.StreamSubjects.Select(l => l.StreamId).ToList() };
        if (request.Name is not null)
        {
            var name = ApiCommon.Clean(request.Name);
            if (name is null || name.Length > 100) return ApiCommon.Problem(400, "Invalid name");
            if (await db.Subjects.AnyAsync(s => s.Id != subjectId && s.Name == name, ct))
                return ApiCommon.Problem(409, "Duplicate subject", "Another subject already has this name.");
            subject.Name = name;
        }
        if (request.StreamIds is not null)
        {
            if (await ValidateStreamsAsync(db, request.StreamIds, ct) is { } bad) return ApiCommon.Problem(400, "Invalid streams", bad);
            var removed = subject.StreamSubjects.Where(l => !request.StreamIds.Contains(l.StreamId)).ToList();
            foreach (var link in removed)
                if (await db.StudentProfiles.AnyAsync(p => p.StreamId == link.StreamId &&
                        db.StudentSubjects.Any(x => x.StudentProfileId == p.Id && x.SubjectId == subjectId), ct))
                    return ApiCommon.Problem(409, "Stream in use", "Students in that stream study this subject; keep the link.");
            db.StreamSubjects.RemoveRange(removed);
            foreach (var id in request.StreamIds.Where(id => subject.StreamSubjects.All(l => l.StreamId != id)))
                db.StreamSubjects.Add(new StreamSubject { StreamId = id, SubjectId = subjectId, IsMandatory = false });
        }
        if (request.IsActive is not null) subject.IsActive = request.IsActive.Value; // existing classes/students keep it
        db.Audit(principal.UserId(), request.IsActive == false ? "SubjectDeactivated" : "SubjectUpdated", "Subject", subjectId, reason,
            before, new { subject.Name, subject.IsActive, request.StreamIds }, time.GetUtcNow());
        await db.SaveChangesAsync(ct);
        return Results.Ok((await Rows(db, subjectId, ct)).Single());
    }

    private static async Task<IResult> CreateClass(AdminCreateClassRequest request, ClaimsPrincipal principal, URGuruDbContext db,
        TimeProvider time, CancellationToken ct)
    {
        var title = ApiCommon.Clean(request.Title);
        if (title is null || title.Length > 200 || request.Description?.Length > 2000)
            return ApiCommon.Problem(400, "Invalid course", "Title (max 200) is required; description max 2000.");
        if (request.Grade is not (12 or 13) || !Mediums.Contains(request.Medium))
            return ApiCommon.Problem(400, "Invalid course", "Grade must be 12 or 13 and medium Tamil, Sinhala or English.");
        var subjectIds = request.SubjectIds?.Distinct().ToList() ?? [];
        if (subjectIds.Count is 0 or > 3 || await db.Subjects.CountAsync(s => subjectIds.Contains(s.Id) && s.IsActive, ct) != subjectIds.Count)
            return ApiCommon.Problem(400, "Invalid subjects", "Choose 1–3 active subjects.");
        var tutor = await db.TeacherProfiles.SingleOrDefaultAsync(t => t.Id == request.TeacherProfileId &&
            t.VerificationStatus == VerificationStatus.Approved, ct);
        if (tutor is null) return ApiCommon.Problem(404, "Tutor not found", "Courses can only be created for approved tutors.");
        var now = time.GetUtcNow();
        var cls = new ClassOffering
        {
            Id = Guid.NewGuid(), TeacherProfileId = tutor.Id, Title = title, Description = request.Description?.Trim() ?? "",
            Grade = request.Grade, Medium = request.Medium, Status = ClassStatus.Draft, CreatedAtUtc = now
        };
        foreach (var id in subjectIds) cls.ClassSubjects.Add(new ClassSubject { ClassOfferingId = cls.Id, SubjectId = id });
        db.ClassOfferings.Add(cls);
        db.Notify(tutor.UserId, "ClassCreatedByAdmin", $"New course: {title}",
            "An admin created this course for you. Add or review its batches; it becomes visible once published.", "ClassOffering", cls.Id, now);
        db.Audit(principal.UserId(), "ClassCreatedByAdmin", "ClassOffering", cls.Id, $"Course '{title}' created for tutor {tutor.TeacherCode}.",
            after: new { title, request.Grade, request.Medium, subjectIds }, at: now);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/admin/classes/{cls.Id}", new CreatedResponse(cls.Id, cls.ClassCode, $"Course {cls.ClassCode} created as Draft."));
    }

    private static async Task<IResult> CreateBatch(Guid classId, AdminCreateBatchRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        var cls = await db.ClassOfferings.SingleOrDefaultAsync(c => c.Id == classId, ct);
        if (cls is null) return ApiCommon.NotFound("Course");
        if (cls.Status == ClassStatus.Archived) return ApiCommon.Problem(409, "Course archived");
        var name = ApiCommon.Clean(request.BatchName);
        var now = time.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var policy = await PaymentEndpoints.ActivePolicyAsync(db, now, ct);
        var maxCapacity = Math.Min(20, policy?.MaximumBatchCapacity ?? 20);
        if (name is null || name.Length > 100) return ApiCommon.Problem(400, "Invalid batch", "Batch name (max 100) is required.");
        if (request.Capacity < 1 || request.Capacity > maxCapacity)
            return ApiCommon.Problem(400, "Invalid capacity", $"Capacity must be between 1 and {maxCapacity}.");
        if (request.StartsOn < today || request.EndsOn < request.StartsOn || request.EndsOn > request.StartsOn.AddYears(1))
            return ApiCommon.Problem(400, "Invalid dates", "Start today or later; end on/after the start and within a year.");
        var schedules = request.Schedules ?? [];
        if (schedules.Count is 0 or > 7) return ApiCommon.Problem(400, "Invalid schedule", "Add 1–7 weekly time slots.");
        if (schedules.Any(s => s.EndTime <= s.StartTime || (s.EndTime - s.StartTime) > TimeSpan.FromHours(6)))
            return ApiCommon.Problem(400, "Invalid schedule", "Each slot must end after it starts and last at most 6 hours.");
        if (schedules.Any(a => schedules.Any(b => !ReferenceEquals(a, b) && a.DayOfWeek == b.DayOfWeek &&
                a.StartTime < b.EndTime && b.StartTime < a.EndTime)))
            return ApiCommon.Problem(400, "Invalid schedule", "Weekly slots overlap.");
        // The tutor cannot teach two active batches at the same time.
        var tutorSlots = await db.BatchSchedules.AsNoTracking()
            .Where(s => s.Batch.ClassOffering.TeacherProfileId == cls.TeacherProfileId &&
                        s.Batch.Status != BatchStatus.Cancelled && s.Batch.Status != BatchStatus.Completed &&
                        s.Batch.StartsOn <= request.EndsOn && s.Batch.EndsOn >= request.StartsOn)
            .Select(s => new { s.DayOfWeek, s.StartTime, s.EndTime, s.Batch.BatchName }).ToListAsync(ct);
        var clash = tutorSlots.FirstOrDefault(t => schedules.Any(s => s.DayOfWeek == t.DayOfWeek && s.StartTime < t.EndTime && t.StartTime < s.EndTime));
        if (clash is not null)
            return ApiCommon.Problem(409, "Tutor busy", $"The tutor already teaches '{clash.BatchName}' on {clash.DayOfWeek} {clash.StartTime:HH\\:mm}–{clash.EndTime:HH\\:mm}.");

        var batch = new ClassBatch
        {
            Id = Guid.NewGuid(), ClassOfferingId = classId, BatchName = name, Capacity = request.Capacity, Status = BatchStatus.Draft,
            StartsOn = request.StartsOn, EndsOn = request.EndsOn, CreatedAtUtc = now
        };
        foreach (var s in schedules)
            batch.BatchSchedules.Add(new BatchSchedule { Id = Guid.NewGuid(), BatchId = batch.Id, DayOfWeek = s.DayOfWeek,
                StartTime = s.StartTime, EndTime = s.EndTime, TimeZoneId = "Asia/Colombo", EffectiveFrom = request.StartsOn });
        db.ClassBatches.Add(batch);
        cls.UpdatedAtUtc = now;
        db.Audit(principal.UserId(), "BatchCreatedByAdmin", "ClassOffering", classId, $"Batch '{name}' added ({schedules.Count} weekly slots).",
            after: new { name, request.Capacity, request.StartsOn, request.EndsOn }, at: now);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/batches/{batch.Id}", new CreatedResponse(batch.Id, null, $"Batch '{name}' created as Draft."));
    }

    private static async Task<IResult> CreateSession(Guid batchId, CreateLiveSessionRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        var batch = await db.ClassBatches.Include(b => b.ClassOffering).SingleOrDefaultAsync(b => b.Id == batchId, ct);
        if (batch is null) return ApiCommon.NotFound("Batch");
        var now = time.GetUtcNow();
        var (problem, session) = await LiveSessionEndpoints.CreateSessionAsync(db, batch, request, principal.UserId(), now, ct);
        if (problem is not null) return problem;
        var tutorUser = await db.TeacherProfiles.Where(t => t.Id == batch.ClassOffering.TeacherProfileId).Select(t => t.UserId).SingleAsync(ct);
        db.Notify(tutorUser, "LiveSessionScheduledByAdmin", $"Live class scheduled for you: {session!.Title}",
            $"An admin scheduled '{session.Title}' for '{batch.BatchName}' at {session.ScheduledStartAtUtc:yyyy-MM-dd HH:mm} UTC. You are the host.",
            "LiveSession", session.Id, now);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/batches/{batchId}/sessions", LiveSessionEndpoints.ToResponse(session));
    }
}
