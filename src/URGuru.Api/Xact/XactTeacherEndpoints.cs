using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Classes;
using URGuru.Api.Common;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Security;
using URGuru.Integrations.Abstractions;
using URGuru.Modules.Assessment.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Xact;

public sealed record CreateTeacherPaperRequest(string Title, Guid SubjectId, string Medium, int DurationMinutes,
    IReadOnlyList<string> QuestionIds);
public sealed record TeacherPaperSummary(Guid Id, string Title, Guid SubjectId, string Medium, int DurationMinutes,
    int QuestionCount, string Status, DateTimeOffset CreatedAtUtc, int AssignedStudents);
public sealed record TeacherPaperQuestion(Guid QuestionId, int Position, string ExternalQuestionId, string Stem,
    IReadOnlyList<string> Options, int? CorrectOption, string? Explanation);
public sealed record TeacherPaperResponse(Guid Id, string Title, Guid SubjectId, string Medium, int DurationMinutes,
    int QuestionCount, string Status, DateTimeOffset CreatedAtUtc, IReadOnlyList<TeacherPaperQuestion> Questions);
public sealed record AssignPaperRequest(IReadOnlyList<Guid>? StudentIds, Guid? BatchId, DateTimeOffset? DueAtUtc);
public sealed record AssignPaperResponse(Guid? AssignmentId, int AssignedCount, IReadOnlyList<Guid> AlreadyAssigned);
public sealed record StudentAssignmentDto(Guid AssignmentId, Guid ExamId, string Title, string TeacherName,
    int QuestionCount, int DurationMinutes, DateTimeOffset AssignedAtUtc, DateTimeOffset? DueAtUtc, string Status,
    Guid? AttemptId, DateTimeOffset? CompletedAtUtc, decimal? Score);
public sealed record AssignmentStudentResult(Guid StudentId, string StudentName, string Status, Guid? AttemptId,
    DateTimeOffset? CompletedAtUtc, decimal? Score, int CorrectCount, int IncorrectCount, int UnansweredCount);
public sealed record AssignmentResultsResponse(Guid AssignmentId, Guid ExamId, string Title, DateTimeOffset? DueAtUtc,
    int AssignedCount, int CompletedCount, decimal? AverageScore, IReadOnlyList<AssignmentStudentResult> Students);

public static class XactTeacherEndpoints
{
    public static IEndpointRouteBuilder MapXactTeacherEndpoints(this IEndpointRouteBuilder app)
    {
        var teacher = app.MapGroup("/api/v1/xact/teacher").WithTags("XACT Teacher").NoStore()
            .RequireAuthorization(AuthorizationPolicies.ApprovedTeacher);
        teacher.MapPost("/papers", Create).Produces<TeacherPaperResponse>(201).ProducesProblem(400)
            .ProducesProblem(503).WithSummary("Create teacher MCQ paper")
            .WithDescription("Uses permitted external question references only; no local question authoring.");
        teacher.MapGet("/papers", List).Produces<PagedResult<TeacherPaperSummary>>(200).WithSummary("List my teacher papers");
        teacher.MapGet("/papers/{paperId:guid}", Get).Produces<TeacherPaperResponse>(200).ProducesProblem(404)
            .ProducesProblem(503).WithSummary("View teacher paper").WithDescription("Owner view including answer keys.");
        teacher.MapPost("/papers/{paperId:guid}/assign", Assign).Produces<AssignPaperResponse>(200)
            .ProducesProblem(400).ProducesProblem(404).WithSummary("Assign paper")
            .WithDescription("Assign to students entitled in the teacher's batches. Duplicate assignments are skipped.");
        teacher.MapGet("/assignments/{assignmentId:guid}/results", Results_).Produces<AssignmentResultsResponse>(200)
            .ProducesProblem(404).WithSummary("Get students assignment results");

        app.MapGroup("/api/v1/xact/me").WithTags("XACT Teacher").NoStore().MapGet("/assignments", MyAssignments)
            .RequireAuthorization(AuthorizationPolicies.StudentOnly)
            .Produces<PagedResult<StudentAssignmentDto>>(200).WithSummary("List assigned papers");
        return app;
    }

    private static async Task<(TeacherProfile? Teacher, XactExam? Paper)> OwnedPaperAsync(URGuruDbContext db,
        ClaimsPrincipal principal, Guid paperId, CancellationToken ct)
    {
        var teacher = await db.ApprovedTeacherAsync(principal.UserId() ?? Guid.Empty, ct);
        if (teacher is null) return (null, null);
        var paper = await db.XactExams.Include(e => e.Questions).SingleOrDefaultAsync(e => e.Id == paperId &&
            e.OwnerTeacherId == teacher.Id && e.ExamType == "TeacherPaper", ct);
        return (teacher, paper);
    }

    internal static async Task<IResult> BuildPaperAsync(XactExam paper, IXactQuestionSource source, CancellationToken ct,
        int status = 200)
    {
        var ordered = paper.Questions.OrderBy(q => q.Position).ToList();
        var ids = ordered.Select(q => q.ExternalQuestionId).ToList();
        var content = await XactExamEndpoints.ContentAsync(source, ids, ct);
        if (content is null) return XactSupport.Unavailable();
        IReadOnlyList<XactSourceQuestionWithAnswer> keys;
        try { keys = await source.GetAnswerKeysAsync(ids, ct); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            return XactSupport.Unavailable();
        }
        var keyMap = keys.GroupBy(k => k.QuestionId).ToDictionary(g => g.Key, g => g.First());
        var response = new TeacherPaperResponse(paper.Id, paper.Title, paper.SubjectId, paper.Medium,
            paper.DurationMinutes, paper.QuestionCount, paper.Status.ToString(), paper.CreatedAtUtc,
            ordered.Select(q =>
            {
                content.TryGetValue(q.ExternalQuestionId, out var c);
                keyMap.TryGetValue(q.ExternalQuestionId, out var k);
                return new TeacherPaperQuestion(q.Id, q.Position, q.ExternalQuestionId, c?.Stem ?? "[Unavailable]",
                    c?.Options ?? [], k?.CorrectOptionIndex, k?.Explanation);
            }).ToList());
        return status == 201 ? Results.Created($"/api/v1/xact/teacher/papers/{paper.Id}", response) : Results.Ok(response);
    }

    private static async Task<IResult> Create(CreateTeacherPaperRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, IXactQuestionSource source, TimeProvider time, CancellationToken ct)
    {
        var teacher = await db.ApprovedTeacherAsync(principal.UserId() ?? Guid.Empty, ct);
        if (teacher is null) return ApiCommon.NotFound("Teacher profile");
        var title = ApiCommon.Clean(request.Title);
        var medium = ApiCommon.Clean(request.Medium);
        var ids = (request.QuestionIds ?? []).Select(i => i?.Trim()).Where(i => !string.IsNullOrEmpty(i))
            .Select(i => i!).ToList();
        if (title is null || title.Length > 200 || medium is null || request.DurationMinutes is < 5 or > 240)
            return ApiCommon.Problem(400, "Invalid paper", "Title (max 200), medium and duration (5-240 min) are required.");
        if (ids.Count is < 1 or > XactSupport.MaxQuestionsPerExam || ids.Distinct().Count() != ids.Count)
            return ApiCommon.Problem(400, "Invalid questions",
                $"Provide 1-{XactSupport.MaxQuestionsPerExam} distinct external question ids.");
        var code = await XactSupport.SubjectCodeAsync(db, request.SubjectId, ct);
        if (code is null) return ApiCommon.Problem(400, "Unknown subject");
        var content = await XactExamEndpoints.ContentAsync(source, ids, ct);
        if (content is null) return XactSupport.Unavailable();
        var invalid = ids.Where(i => !content.TryGetValue(i, out var q) ||
            !string.Equals(q.SubjectCode, code, StringComparison.OrdinalIgnoreCase)).ToList();
        if (invalid.Count > 0)
            return ApiCommon.Problem(400, "Ineligible questions",
                $"Unknown or wrong-subject question ids: {string.Join(", ", invalid.Take(10))}");

        var sourceRow = await XactSupport.SourceRowAsync(db, source, ct);
        var paper = new XactExam
        {
            Id = Guid.NewGuid(), ExamType = "TeacherPaper", SubjectId = request.SubjectId, Medium = medium,
            OwnerTeacherId = teacher.Id, Title = title, DurationMinutes = request.DurationMinutes,
            QuestionCount = ids.Count, Status = XactExamStatus.Published, CreatedAtUtc = time.GetUtcNow()
        };
        for (var i = 0; i < ids.Count; i++)
            paper.Questions.Add(new XactExamQuestion
            {
                Id = Guid.NewGuid(), ExamId = paper.Id, ExternalQuestionSourceId = sourceRow.Id,
                ExternalQuestionId = ids[i], Position = i + 1
            });
        db.XactExams.Add(paper);
        await db.SaveChangesAsync(ct);
        return await BuildPaperAsync(paper, source, ct, 201);
    }

    private static async Task<IResult> List(int? page, int? pageSize, ClaimsPrincipal principal, URGuruDbContext db,
        CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        var teacher = await db.ApprovedTeacherAsync(principal.UserId() ?? Guid.Empty, ct);
        if (teacher is null) return ApiCommon.NotFound("Teacher profile");
        return Results.Ok(await db.XactExams.AsNoTracking()
            .Where(e => e.OwnerTeacherId == teacher.Id && e.ExamType == "TeacherPaper")
            .OrderByDescending(e => e.CreatedAtUtc).ThenBy(e => e.Id)
            .Select(e => new TeacherPaperSummary(e.Id, e.Title, e.SubjectId, e.Medium, e.DurationMinutes,
                e.QuestionCount, e.Status.ToString(), e.CreatedAtUtc,
                db.XactAssignmentStudents.Count(s => s.Assignment.ExamId == e.Id)))
            .ToPagedAsync(p, size, ct));
    }

    private static async Task<IResult> Get(Guid paperId, ClaimsPrincipal principal, URGuruDbContext db,
        IXactQuestionSource source, CancellationToken ct)
    {
        var (_, paper) = await OwnedPaperAsync(db, principal, paperId, ct);
        return paper is null ? ApiCommon.NotFound("Paper") : await BuildPaperAsync(paper, source, ct);
    }

    private static async Task<IResult> Assign(Guid paperId, AssignPaperRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        var (teacher, paper) = await OwnedPaperAsync(db, principal, paperId, ct);
        if (teacher is null || paper is null) return ApiCommon.NotFound("Paper");
        if (paper.Status != XactExamStatus.Published)
            return ApiCommon.Problem(409, "Paper not available", "This paper was withdrawn or returned for corrections by an admin.");
        var now = time.GetUtcNow();
        if (request.DueAtUtc is { } due && due <= now.AddMinutes(paper.DurationMinutes))
            return ApiCommon.Problem(400, "Invalid due date", "Due date must leave time to complete the paper.");
        var requested = request.StudentIds?.Distinct().ToList() ?? [];
        if (requested.Count == 0 && request.BatchId is null)
            return ApiCommon.Problem(400, "No recipients", "Provide studentIds and/or batchId.");
        if (requested.Count > 500) return ApiCommon.Problem(400, "Too many students");
        if (request.BatchId is { } batchId && !await db.TeacherOwnsBatchAsync(teacher.Id, batchId, ct))
            return ApiCommon.NotFound("Batch");

        // Eligible = paid, active entitlement in one of this teacher's batches (or the given batch).
        var eligible = await db.EntitledEnrollments(now)
            .Where(e => e.Batch.ClassOffering.TeacherProfileId == teacher.Id &&
                        (request.BatchId == null || e.BatchId == request.BatchId))
            .Select(e => e.StudentId).Distinct().ToListAsync(ct);
        var targets = requested.Count > 0 ? requested : eligible;
        var ineligible = targets.Except(eligible).ToList();
        if (ineligible.Count > 0)
            return ApiCommon.Problem(400, "Ineligible students",
                $"Students not enrolled in your batches: {string.Join(", ", ineligible.Take(10))}");
        var already = await db.XactAssignmentStudents.Where(s => s.Assignment.ExamId == paper.Id &&
                s.Assignment.Status == XactAssignmentStatus.Active && targets.Contains(s.StudentId))
            .Select(s => s.StudentId).Distinct().ToListAsync(ct);
        var fresh = targets.Except(already).ToList();
        if (fresh.Count == 0) return Results.Ok(new AssignPaperResponse(null, 0, already));

        var assignment = new XactAssignment
        {
            Id = Guid.NewGuid(), ExamId = paper.Id, TeacherProfileId = teacher.Id, BatchId = request.BatchId,
            AssignedAtUtc = now, DueAtUtc = request.DueAtUtc, Status = XactAssignmentStatus.Active
        };
        foreach (var studentId in fresh)
            assignment.AssignmentStudents.Add(new XactAssignmentStudent
            {
                Id = Guid.NewGuid(), AssignmentId = assignment.Id, StudentId = studentId, AssignedAtUtc = now
            });
        db.XactAssignments.Add(assignment);
        foreach (var userId in await db.StudentProfiles.Where(s => fresh.Contains(s.Id)).Select(s => s.UserId)
                     .ToListAsync(ct))
            db.Notify(userId, "XactPaperAssigned", $"New XACT paper: {paper.Title}",
                request.DueAtUtc is null ? "Your teacher assigned a new MCQ paper."
                    : $"Your teacher assigned a new MCQ paper due {request.DueAtUtc:yyyy-MM-dd HH:mm} UTC.",
                "XactAssignment", assignment.Id, now);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new AssignPaperResponse(assignment.Id, fresh.Count, already));
    }

    private static async Task<IResult> MyAssignments(int? page, int? pageSize, ClaimsPrincipal principal,
        URGuruDbContext db, CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        var student = await db.StudentProfileAsync(principal.UserId() ?? Guid.Empty, ct);
        if (student is null) return ApiCommon.NotFound("Student profile");
        var query = from s in db.XactAssignmentStudents.AsNoTracking()
                    join a in db.XactAssignments.AsNoTracking() on s.AssignmentId equals a.Id
                    join t in db.TeacherProfiles.AsNoTracking() on a.TeacherProfileId equals t.Id
                    join u in db.Users.AsNoTracking() on t.UserId equals u.Id
                    where s.StudentId == student.Id && a.Status == XactAssignmentStatus.Active
                    orderby s.AssignedAtUtc descending, s.Id
                    select new StudentAssignmentDto(a.Id, a.ExamId, a.Exam.Title, u.FullName, a.Exam.QuestionCount,
                        a.Exam.DurationMinutes, s.AssignedAtUtc, a.DueAtUtc,
                        s.CompletedAtUtc != null ? "Completed" : s.AttemptId != null ? "InProgress" : "NotStarted",
                        s.AttemptId, s.CompletedAtUtc,
                        db.XactAttempts.Where(x => x.Id == s.AttemptId).Select(x => x.Score).FirstOrDefault());
        return Results.Ok(await query.ToPagedAsync(p, size, ct));
    }

    private static async Task<IResult> Results_(Guid assignmentId, ClaimsPrincipal principal, URGuruDbContext db,
        CancellationToken ct)
    {
        var teacher = await db.ApprovedTeacherAsync(principal.UserId() ?? Guid.Empty, ct);
        var assignment = teacher is null ? null : await db.XactAssignments.AsNoTracking().Include(a => a.Exam)
            .SingleOrDefaultAsync(a => a.Id == assignmentId && a.TeacherProfileId == teacher.Id, ct);
        if (assignment is null) return ApiCommon.NotFound("Assignment");
        var rows = await (from s in db.XactAssignmentStudents.AsNoTracking()
                          join sp in db.StudentProfiles.AsNoTracking() on s.StudentId equals sp.Id
                          join u in db.Users.AsNoTracking() on sp.UserId equals u.Id
                          from att in db.XactAttempts.AsNoTracking().Where(x => x.Id == s.AttemptId).DefaultIfEmpty()
                          where s.AssignmentId == assignmentId
                          orderby u.FullName
                          select new AssignmentStudentResult(s.StudentId, u.FullName,
                              s.CompletedAtUtc != null ? "Completed" : s.AttemptId != null ? "InProgress" : "NotStarted",
                              s.AttemptId, s.CompletedAtUtc, s.CompletedAtUtc != null ? att!.Score : null,
                              s.CompletedAtUtc != null ? att!.CorrectCount : 0,
                              s.CompletedAtUtc != null ? att!.IncorrectCount : 0,
                              s.CompletedAtUtc != null ? att!.UnansweredCount : 0)).ToListAsync(ct);
        var scores = rows.Where(r => r.Score is not null).Select(r => r.Score!.Value).ToList();
        return Results.Ok(new AssignmentResultsResponse(assignment.Id, assignment.ExamId, assignment.Exam.Title,
            assignment.DueAtUtc, rows.Count, rows.Count(r => r.Status == "Completed"),
            scores.Count == 0 ? null : Math.Round(scores.Average(), 2), rows));
    }
}
