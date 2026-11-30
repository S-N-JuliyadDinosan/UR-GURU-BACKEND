using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Classes;
using URGuru.Api.Common;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Security;
using URGuru.Integrations.Abstractions;
using URGuru.Modules.Assessment.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Xact;

public sealed record CreateXactExamRequest(Guid SubjectId, string Mode, string? Medium, string? PaperId,
    IReadOnlyList<string>? TopicIds, int? Year, int QuestionCount, int DurationMinutes, string? Difficulty);
public sealed record XactExamQuestionDto(Guid QuestionId, int Position, string Stem, IReadOnlyList<string> Options);
public sealed record XactExamResponse(Guid Id, string Title, string ExamType, Guid SubjectId, string Medium,
    int DurationMinutes, int QuestionCount, string Status, DateTimeOffset CreatedAtUtc,
    IReadOnlyList<XactExamQuestionDto> Questions);
public sealed record SaveAnswerRequest(int? SelectedOption);
public sealed record AttemptAnswerDto(Guid QuestionId, int? SelectedOption, DateTimeOffset SavedAtUtc);
public sealed record XactAttemptResponse(Guid Id, Guid ExamId, string Status, DateTimeOffset StartedAtUtc,
    DateTimeOffset DeadlineAtUtc, int RemainingSeconds, DateTimeOffset? SubmittedAtUtc,
    IReadOnlyList<AttemptAnswerDto> Answers);
public sealed record XactResultQuestion(Guid QuestionId, int Position, string Stem, IReadOnlyList<string> Options,
    int? SelectedOption, int? CorrectOption, string Outcome, string? Explanation);
public sealed record XactResultResponse(Guid AttemptId, Guid ExamId, string ExamTitle, string Status, decimal Score,
    int CorrectCount, int IncorrectCount, int UnansweredCount, int TotalQuestions, DateTimeOffset? SubmittedAtUtc,
    IReadOnlyList<XactResultQuestion> Questions);
public sealed record XactAttemptSummary(Guid AttemptId, Guid ExamId, string ExamTitle, string ExamType, string Status,
    DateTimeOffset StartedAtUtc, DateTimeOffset? SubmittedAtUtc, decimal? Score, int CorrectCount, int TotalQuestions);

public static class XactExamEndpoints
{
    /// <summary>Network/clock grace for autosave and submission after the server deadline.</summary>
    public static readonly TimeSpan SubmitGrace = TimeSpan.FromSeconds(30);

    public static IEndpointRouteBuilder MapXactExamEndpoints(this IEndpointRouteBuilder app)
    {
        var xact = app.MapGroup("/api/v1/xact").WithTags("XACT Exams").NoStore()
            .RequireAuthorization(AuthorizationPolicies.StudentOnly);
        xact.MapPost("/exams", Create).Produces<XactExamResponse>(201).ProducesProblem(400).ProducesProblem(409)
            .ProducesProblem(503).WithSummary("Create exam from eligible questions");
        xact.MapGet("/exams/{examId:guid}", Get).Produces<XactExamResponse>(200).ProducesProblem(404)
            .ProducesProblem(503).WithSummary("Get exam questions")
            .WithDescription("Randomised questions without correct answers.");
        xact.MapPost("/exams/{examId:guid}/attempts", Start).Produces<XactAttemptResponse>(201)
            .Produces<XactAttemptResponse>(200).ProducesProblem(404).ProducesProblem(409)
            .WithSummary("Start or resume attempt").WithDescription("Idempotent: returns the in-progress attempt if any.");
        xact.MapGet("/attempts/{attemptId:guid}", GetAttempt).Produces<XactAttemptResponse>(200).ProducesProblem(404)
            .WithSummary("Get active attempt");
        xact.MapPut("/attempts/{attemptId:guid}/answers/{questionId:guid}", SaveAnswer)
            .Produces<AttemptAnswerDto>(200).ProducesProblem(400).ProducesProblem(404).ProducesProblem(409)
            .WithSummary("Save one answer");
        xact.MapPost("/attempts/{attemptId:guid}/submit", Submit).Produces<XactResultResponse>(200)
            .ProducesProblem(404).ProducesProblem(503).WithSummary("Submit and score attempt");
        xact.MapGet("/attempts/{attemptId:guid}/result", Result).Produces<XactResultResponse>(200)
            .ProducesProblem(404).ProducesProblem(409).ProducesProblem(503).WithSummary("Get score and explanations");
        xact.MapGet("/me/attempts", MyAttempts).Produces<PagedResult<XactAttemptSummary>>(200)
            .WithSummary("List previous attempts");
        return app;
    }

    internal static async Task<IReadOnlyDictionary<string, XactSourceQuestion>?> ContentAsync(
        IXactQuestionSource source, IEnumerable<string> ids, CancellationToken ct)
    {
        if (!source.IsAvailable) return null;
        try
        {
            return (await source.GetQuestionsByIdsAsync(ids.ToList(), ct))
                .GroupBy(q => q.QuestionId).ToDictionary(g => g.Key, g => g.First());
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            return null;
        }
    }

    internal static async Task<XactExamResponse?> ToExamAsync(XactExam exam, IXactQuestionSource source,
        CancellationToken ct)
    {
        var ordered = exam.Questions.OrderBy(q => q.Position).ToList();
        var content = await ContentAsync(source, ordered.Select(q => q.ExternalQuestionId), ct);
        if (content is null) return null;
        var questions = ordered.Select(q => content.TryGetValue(q.ExternalQuestionId, out var c)
            ? new XactExamQuestionDto(q.Id, q.Position, c.Stem, c.Options)
            : new XactExamQuestionDto(q.Id, q.Position, "[Question no longer available from source]", [])).ToList();
        return new XactExamResponse(exam.Id, exam.Title, exam.ExamType, exam.SubjectId, exam.Medium,
            exam.DurationMinutes, exam.QuestionCount, exam.Status.ToString(), exam.CreatedAtUtc, questions);
    }

    /// <summary>Student may sit an exam they generated, or a teacher paper assigned to them.</summary>
    private static async Task<(StudentProfile? Student, XactExam? Exam)> AccessibleExamAsync(URGuruDbContext db,
        ClaimsPrincipal principal, Guid examId, CancellationToken ct)
    {
        var student = await db.StudentProfileAsync(principal.UserId() ?? Guid.Empty, ct);
        if (student is null) return (null, null);
        var exam = await db.XactExams.Include(e => e.Questions).SingleOrDefaultAsync(e => e.Id == examId &&
            e.Status == XactExamStatus.Published &&
            (e.OwnerStudentId == student.Id || db.XactAssignmentStudents.Any(s => s.StudentId == student.Id &&
                s.Assignment.ExamId == e.Id && s.Assignment.Status == XactAssignmentStatus.Active)), ct);
        return (student, exam);
    }

    private static async Task<IResult> Create(CreateXactExamRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, IXactQuestionSource source, TimeProvider time, CancellationToken ct)
    {
        var student = await db.StudentProfileAsync(principal.UserId() ?? Guid.Empty, ct);
        if (student is null) return ApiCommon.NotFound("Student profile");
        if (request.Mode is not ("Practice" or "Mock"))
            return ApiCommon.Problem(400, "Invalid mode", "Mode must be Practice or Mock.");
        if (!string.IsNullOrWhiteSpace(request.Difficulty))
            return ApiCommon.Problem(400, "Difficulty not supported",
                "The question source does not expose difficulty levels; they are not simulated.");
        if (request.QuestionCount is < 1 or > XactSupport.MaxQuestionsPerExam || request.DurationMinutes is < 5 or > 240)
            return ApiCommon.Problem(400, "Invalid configuration",
                $"questionCount must be 1-{XactSupport.MaxQuestionsPerExam} and durationMinutes 5-240.");
        if (request.TopicIds?.Count > 20) return ApiCommon.Problem(400, "Too many topics");
        var code = await XactSupport.SubjectCodeAsync(db, request.SubjectId, ct);
        if (code is null) return ApiCommon.Problem(400, "Unknown subject");
        var medium = ApiCommon.Clean(request.Medium) ?? student.Medium;
        if (!source.IsAvailable) return XactSupport.Unavailable();
        IReadOnlyList<XactSourceQuestion> pool;
        try
        {
            pool = await source.GetQuestionsAsync(new XactQuestionQuery(code, medium, ApiCommon.Clean(request.PaperId),
                request.TopicIds, request.Year, 500), ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            return XactSupport.Unavailable();
        }
        if (pool.Count == 0)
            return ApiCommon.Problem(409, "No eligible questions", "No questions match the selected paper/topics/medium.");
        var picked = pool.DistinctBy(q => q.QuestionId).OrderBy(_ => RandomNumberGenerator.GetInt32(int.MaxValue))
            .Take(request.QuestionCount).ToList();
        var now = time.GetUtcNow();
        var sourceRow = await XactSupport.SourceRowAsync(db, source, ct);
        var subjectName = await db.Subjects.Where(s => s.Id == request.SubjectId).Select(s => s.Name).SingleAsync(ct);
        var exam = new XactExam
        {
            Id = Guid.NewGuid(), ExamType = request.Mode, SubjectId = request.SubjectId, Medium = medium,
            OwnerStudentId = student.Id, DurationMinutes = request.DurationMinutes, QuestionCount = picked.Count,
            Status = XactExamStatus.Published, CreatedAtUtc = now,
            Title = ApiCommon.Truncate($"{subjectName} {request.Mode}" +
                (request.PaperId is not null ? $" – {request.PaperId}" : request.Year is not null ? $" – {request.Year}" : ""), 200)
        };
        for (var i = 0; i < picked.Count; i++)
            exam.Questions.Add(new XactExamQuestion
            {
                Id = Guid.NewGuid(), ExamId = exam.Id, ExternalQuestionSourceId = sourceRow.Id,
                ExternalQuestionId = picked[i].QuestionId, Position = i + 1
            });
        db.XactExams.Add(exam);
        await db.SaveChangesAsync(ct);
        var response = new XactExamResponse(exam.Id, exam.Title, exam.ExamType, exam.SubjectId, exam.Medium,
            exam.DurationMinutes, exam.QuestionCount, exam.Status.ToString(), exam.CreatedAtUtc,
            picked.Select((q, i) => new XactExamQuestionDto(exam.Questions.Single(x => x.Position == i + 1).Id, i + 1,
                q.Stem, q.Options)).ToList());
        return Results.Created($"/api/v1/xact/exams/{exam.Id}", response);
    }

    private static async Task<IResult> Get(Guid examId, ClaimsPrincipal principal, URGuruDbContext db,
        IXactQuestionSource source, CancellationToken ct)
    {
        var (_, exam) = await AccessibleExamAsync(db, principal, examId, ct);
        if (exam is null) return ApiCommon.NotFound("Exam");
        var response = await ToExamAsync(exam, source, ct);
        return response is null ? XactSupport.Unavailable() : Results.Ok(response);
    }

    private static XactAttemptResponse ToAttempt(XactAttempt a, DateTimeOffset now) => new(a.Id, a.ExamId,
        a.Status.ToString(), a.StartedAtUtc, a.DeadlineAtUtc,
        a.Status == XactAttemptStatus.InProgress ? (int)Math.Max(0, (a.DeadlineAtUtc - now).TotalSeconds) : 0,
        a.SubmittedAtUtc,
        a.Answers.OrderBy(x => x.SavedAtUtc).Select(x => new AttemptAnswerDto(x.ExamQuestionId,
            int.TryParse(x.SelectedOption, out var o) ? o : null, x.SavedAtUtc)).ToList());

    private static async Task<IResult> Start(Guid examId, ClaimsPrincipal principal, URGuruDbContext db,
        IXactQuestionSource source, TimeProvider time, CancellationToken ct)
    {
        var (student, exam) = await AccessibleExamAsync(db, principal, examId, ct);
        if (student is null || exam is null) return ApiCommon.NotFound("Exam");
        var now = time.GetUtcNow();
        var active = await db.XactAttempts.Include(a => a.Answers).Where(a => a.ExamId == examId &&
            a.StudentId == student.Id && a.Status == XactAttemptStatus.InProgress).FirstOrDefaultAsync(ct);
        if (active is not null)
        {
            if (now <= active.DeadlineAtUtc + SubmitGrace) return Results.Ok(ToAttempt(active, now));
            await FinalizeAsync(db, active, source, now, ct); // timed out; scored best-effort
        }

        var assignment = exam.OwnerStudentId == student.Id ? null : await db.XactAssignmentStudents
            .Include(s => s.Assignment)
            .Where(s => s.StudentId == student.Id && s.Assignment.ExamId == examId &&
                        s.Assignment.Status == XactAssignmentStatus.Active)
            .OrderByDescending(s => s.AssignedAtUtc).FirstOrDefaultAsync(ct);
        if (assignment is not null)
        {
            if (assignment.CompletedAtUtc is not null || assignment.AttemptId is not null)
                return ApiCommon.Problem(409, "Already attempted", "This assigned paper has already been attempted.");
            if (assignment.Assignment.DueAtUtc is { } due && now > due)
                return ApiCommon.Problem(409, "Assignment overdue", "The due date for this paper has passed.");
        }

        var deadline = now.AddMinutes(exam.DurationMinutes);
        if (assignment?.Assignment.DueAtUtc is { } dueAt && dueAt < deadline) deadline = dueAt;
        var attempt = new XactAttempt
        {
            Id = Guid.NewGuid(), ExamId = examId, StudentId = student.Id, StartedAtUtc = now, DeadlineAtUtc = deadline,
            Status = XactAttemptStatus.InProgress
        };
        db.XactAttempts.Add(attempt);
        if (assignment is not null) assignment.AttemptId = attempt.Id;
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/xact/attempts/{attempt.Id}", ToAttempt(attempt, now));
    }

    private static async Task<(StudentProfile? Student, XactAttempt? Attempt)> OwnedAttemptAsync(URGuruDbContext db,
        ClaimsPrincipal principal, Guid attemptId, CancellationToken ct)
    {
        var student = await db.StudentProfileAsync(principal.UserId() ?? Guid.Empty, ct);
        if (student is null) return (null, null);
        var attempt = await db.XactAttempts.Include(a => a.Answers).Include(a => a.Exam).ThenInclude(e => e.Questions)
            .SingleOrDefaultAsync(a => a.Id == attemptId && a.StudentId == student.Id, ct);
        return (student, attempt);
    }

    private static async Task<IResult> GetAttempt(Guid attemptId, ClaimsPrincipal principal, URGuruDbContext db,
        IXactQuestionSource source, TimeProvider time, CancellationToken ct)
    {
        var (_, attempt) = await OwnedAttemptAsync(db, principal, attemptId, ct);
        if (attempt is null) return ApiCommon.NotFound("Attempt");
        var now = time.GetUtcNow();
        if (attempt.Status == XactAttemptStatus.InProgress && now > attempt.DeadlineAtUtc + SubmitGrace)
            await FinalizeAsync(db, attempt, source, now, ct);
        return Results.Ok(ToAttempt(attempt, now));
    }

    private static async Task<IResult> SaveAnswer(Guid attemptId, Guid questionId, SaveAnswerRequest request,
        ClaimsPrincipal principal, URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        var (_, attempt) = await OwnedAttemptAsync(db, principal, attemptId, ct);
        if (attempt is null) return ApiCommon.NotFound("Attempt");
        if (attempt.Exam.Questions.All(q => q.Id != questionId)) return ApiCommon.NotFound("Question");
        if (request.SelectedOption is < 0 or > 9) return ApiCommon.Problem(400, "Invalid option");
        var now = time.GetUtcNow();
        if (attempt.Status != XactAttemptStatus.InProgress || now > attempt.DeadlineAtUtc + SubmitGrace)
            return ApiCommon.Problem(409, "Attempt closed", "The attempt is submitted or past its deadline.");
        var answer = attempt.Answers.SingleOrDefault(a => a.ExamQuestionId == questionId);
        if (answer is null)
        {
            answer = new XactAttemptAnswer { Id = Guid.NewGuid(), AttemptId = attempt.Id, ExamQuestionId = questionId };
            db.XactAttemptAnswers.Add(answer);
        }
        answer.SelectedOption = request.SelectedOption?.ToString();
        answer.SavedAtUtc = now;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            // Concurrent first save for the same question: the unique index kept one row; retry as update.
            db.ChangeTracker.Clear();
            var existing = await db.XactAttemptAnswers.SingleAsync(a => a.AttemptId == attemptId &&
                a.ExamQuestionId == questionId, ct);
            existing.SelectedOption = request.SelectedOption?.ToString();
            existing.SavedAtUtc = now;
            await db.SaveChangesAsync(ct);
        }
        return Results.Ok(new AttemptAnswerDto(questionId, request.SelectedOption, now));
    }

    /// <summary>Scores an attempt server-side exactly once. Returns false if answer keys are unavailable.</summary>
    internal static async Task<bool> FinalizeAsync(URGuruDbContext db, XactAttempt attempt, IXactQuestionSource source,
        DateTimeOffset now, CancellationToken ct)
    {
        if (attempt.Status != XactAttemptStatus.InProgress) return true;
        if (!source.IsAvailable) return false;
        IReadOnlyList<XactSourceQuestionWithAnswer> keys;
        try
        {
            keys = await source.GetAnswerKeysAsync(attempt.Exam.Questions.Select(q => q.ExternalQuestionId).ToList(), ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            return false;
        }
        var keyMap = keys.GroupBy(k => k.QuestionId).ToDictionary(g => g.Key, g => g.First().CorrectOptionIndex);
        int correct = 0, incorrect = 0;
        foreach (var question in attempt.Exam.Questions)
        {
            var answer = attempt.Answers.SingleOrDefault(a => a.ExamQuestionId == question.Id);
            if (answer is null || !int.TryParse(answer.SelectedOption, out var selected)) continue;
            answer.IsCorrect = keyMap.TryGetValue(question.ExternalQuestionId, out var key) && key == selected;
            if (answer.IsCorrect == true) correct++; else incorrect++;
        }
        var total = attempt.Exam.Questions.Count;
        attempt.CorrectCount = correct;
        attempt.IncorrectCount = incorrect;
        attempt.UnansweredCount = total - correct - incorrect;
        attempt.Score = total == 0 ? 0 : Math.Round(correct * 100m / total, 2);
        var late = now > attempt.DeadlineAtUtc + SubmitGrace;
        attempt.Status = late ? XactAttemptStatus.TimedOut : XactAttemptStatus.Submitted;
        attempt.SubmittedAtUtc = late ? attempt.DeadlineAtUtc : now;
        foreach (var assigned in await db.XactAssignmentStudents.Where(s => s.AttemptId == attempt.Id).ToListAsync(ct))
            assigned.CompletedAtUtc = attempt.SubmittedAtUtc;
        await db.SaveChangesAsync(ct);
        return true;
    }

    private static async Task<IResult> Submit(Guid attemptId, ClaimsPrincipal principal, URGuruDbContext db,
        IXactQuestionSource source, TimeProvider time, CancellationToken ct)
    {
        var (_, attempt) = await OwnedAttemptAsync(db, principal, attemptId, ct);
        if (attempt is null) return ApiCommon.NotFound("Attempt");
        try
        {
            if (!await FinalizeAsync(db, attempt, source, time.GetUtcNow(), ct)) return XactSupport.Unavailable();
        }
        catch (DbUpdateConcurrencyException)
        {
            return ApiCommon.Problem(409, "Submission in progress", "The attempt was finalised concurrently.");
        }
        return await BuildResultAsync(attempt, source, ct);
    }

    private static async Task<IResult> Result(Guid attemptId, ClaimsPrincipal principal, URGuruDbContext db,
        IXactQuestionSource source, CancellationToken ct)
    {
        var (_, attempt) = await OwnedAttemptAsync(db, principal, attemptId, ct);
        if (attempt is null) return ApiCommon.NotFound("Attempt");
        if (attempt.Status is not (XactAttemptStatus.Submitted or XactAttemptStatus.TimedOut))
            return ApiCommon.Problem(409, "Not submitted", "Results are available after submission.");
        return await BuildResultAsync(attempt, source, ct);
    }

    internal static async Task<IResult> BuildResultAsync(XactAttempt attempt, IXactQuestionSource source,
        CancellationToken ct)
    {
        var ordered = attempt.Exam.Questions.OrderBy(q => q.Position).ToList();
        var ids = ordered.Select(q => q.ExternalQuestionId).ToList();
        var content = await ContentAsync(source, ids, ct);
        IReadOnlyList<XactSourceQuestionWithAnswer> keys;
        try { keys = content is null ? [] : await source.GetAnswerKeysAsync(ids, ct); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            keys = [];
        }
        if (content is null || keys.Count == 0 && ids.Count > 0) return XactSupport.Unavailable();
        var keyMap = keys.GroupBy(k => k.QuestionId).ToDictionary(g => g.Key, g => g.First());
        var rows = ordered.Select(q =>
        {
            content.TryGetValue(q.ExternalQuestionId, out var c);
            keyMap.TryGetValue(q.ExternalQuestionId, out var k);
            var answer = attempt.Answers.SingleOrDefault(a => a.ExamQuestionId == q.Id);
            int? selected = int.TryParse(answer?.SelectedOption, out var s) ? s : null;
            var outcome = selected is null ? "Unanswered" : answer!.IsCorrect == true ? "Correct" : "Incorrect";
            return new XactResultQuestion(q.Id, q.Position, c?.Stem ?? "[Unavailable]", c?.Options ?? [], selected,
                k?.CorrectOptionIndex, outcome, k?.Explanation);
        }).ToList();
        return Results.Ok(new XactResultResponse(attempt.Id, attempt.ExamId, attempt.Exam.Title,
            attempt.Status.ToString(), attempt.Score ?? 0, attempt.CorrectCount, attempt.IncorrectCount,
            attempt.UnansweredCount, ordered.Count, attempt.SubmittedAtUtc, rows));
    }

    private static async Task<IResult> MyAttempts(int? page, int? pageSize, ClaimsPrincipal principal,
        URGuruDbContext db, CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        var student = await db.StudentProfileAsync(principal.UserId() ?? Guid.Empty, ct);
        if (student is null) return ApiCommon.NotFound("Student profile");
        return Results.Ok(await db.XactAttempts.AsNoTracking().Where(a => a.StudentId == student.Id)
            .OrderByDescending(a => a.StartedAtUtc).ThenBy(a => a.Id)
            .Select(a => new XactAttemptSummary(a.Id, a.ExamId, a.Exam.Title, a.Exam.ExamType, a.Status.ToString(),
                a.StartedAtUtc, a.SubmittedAtUtc, a.Score, a.CorrectCount, a.Exam.QuestionCount))
            .ToPagedAsync(p, size, ct));
    }
}
