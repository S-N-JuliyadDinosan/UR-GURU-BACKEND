using System.Data;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Core;
using URGuru.Modules.Assessment.Domain;
using URGuru.Modules.AuditReporting.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Xact;

public sealed class XactExamsService(
    URGuruDbContext db,
    XactSourceService sourceService,
    IOptions<XactPolicyOptions> policyOptions,
    TimeProvider clock,
    ILogger<XactExamsService> logger)
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);
    private static readonly SemaphoreSlim AttemptLock = new(1, 1);

    private static readonly string[] ValidMediums = ["Tamil", "Sinhala", "English"];

    public async Task<IResult> GetAvailabilityAsync(
        ClaimsPrincipal principal,
        Guid? subjectId,
        string? medium,
        CancellationToken ct)
    {
        var student = await ResolveActiveStudentAsync(principal, ct);
        if (student is null)
            return Problem(StatusCodes.Status404NotFound, "Student profile not found.");

        var policy = policyOptions.Value;
        var (policyValid, blockedReason) = policy.ValidateConfigured();

        var effectiveMedium = !string.IsNullOrWhiteSpace(medium) && ValidMediums.Contains(medium.Trim(), StringComparer.OrdinalIgnoreCase)
            ? NormalizeMedium(medium.Trim())
            : student.Medium;

        var studentSubjectIds = await db.StudentSubjects
            .AsNoTracking()
            .Where(ss => ss.StudentProfileId == student.Id)
            .Select(ss => ss.SubjectId)
            .ToListAsync(ct);

        var eligibleSubjectsQuery = db.Subjects
            .AsNoTracking()
            .Where(s => s.IsActive &&
                        s.StreamSubjects.Any(link => link.StreamId == student.StreamId && link.Stream.IsActive));

        if (studentSubjectIds.Count > 0)
            eligibleSubjectsQuery = eligibleSubjectsQuery.Where(s => studentSubjectIds.Contains(s.Id));

        var eligibleSubjects = await eligibleSubjectsQuery
            .OrderBy(s => s.Name)
            .Select(s => new XactAvailabilitySubjectDto(s.Id, s.Code, s.Name))
            .ToListAsync(ct);

        var subjectFilter = subjectId.HasValue ? subjectId.Value.ToString() : null;
        var papers = await sourceService.GetPapersAsync(subjectFilter, null, effectiveMedium, ct);
        var topics = await sourceService.GetTopicsAsync(subjectFilter, effectiveMedium, ct);

        // Scope catalog strictly to the student's eligible subjects
        var eligibleSet = eligibleSubjects.Select(s => s.SubjectId).ToHashSet();
        papers = papers.Where(p => eligibleSet.Contains(p.SubjectId)).ToList();
        topics = topics.Where(t => eligibleSet.Contains(t.SubjectId)).ToList();

        return Results.Ok(new XactAvailabilityResponse(
            PolicyConfigured: policyValid,
            PolicyBlockedReason: blockedReason,
            PolicyVersion: policyValid ? policy.PolicyVersion : null,
            AllowedQuestionCounts: policyValid ? policy.AllowedQuestionCounts.OrderBy(x => x).ToArray() : [],
            AllowedDurationMinutes: policyValid ? policy.AllowedDurationMinutes.OrderBy(x => x).ToArray() : [],
            MarksPerCorrect: policyValid ? policy.MarksPerCorrect : null,
            NegativeMarksPerIncorrect: policyValid ? policy.NegativeMarksPerIncorrect : null,
            MaxAttemptsPerExam: policyValid ? policy.MaxAttemptsPerExam : null,
            AllowUnlimitedAttempts: policyValid && policy.AllowUnlimitedAttempts,
            RevealPolicy: policyValid ? policy.RevealPolicy : null,
            AllowDifficultyFilter: policyValid && policy.AllowDifficultyFilter,
            StudentMedium: effectiveMedium,
            EligibleSubjects: eligibleSubjects,
            ApprovedPapers: papers,
            ApprovedTopics: topics));
    }

    // MVP-10-001: POST /api/v1/xact/exams
    public async Task<IResult> CreateExamAsync(
        ClaimsPrincipal principal,
        CreateXactExamRequest request,
        CancellationToken ct)
    {
        var student = await ResolveActiveStudentAsync(principal, ct);
        if (student is null)
            return Problem(StatusCodes.Status404NotFound, "Student profile not found.");

        var policy = policyOptions.Value;
        var (policyValid, blockedReason) = policy.ValidateConfigured();
        if (!policyValid)
            return Problem(StatusCodes.Status503ServiceUnavailable, blockedReason!);

        var mode = request.Mode?.Trim();
        if (mode is not ("Practice" or "Mock"))
            return Problem(StatusCodes.Status400BadRequest, "Mode must be 'Practice' or 'Mock'.");

        if (request.SubjectId == Guid.Empty)
            return Problem(StatusCodes.Status400BadRequest, "SubjectId is required.");

        var requestedMedium = string.IsNullOrWhiteSpace(request.Medium)
            ? student.Medium
            : request.Medium.Trim();
        if (!ValidMediums.Contains(requestedMedium, StringComparer.OrdinalIgnoreCase))
            return Problem(StatusCodes.Status400BadRequest, "Medium must be Tamil, Sinhala, or English.");
        var normalizedMedium = NormalizeMedium(requestedMedium);

        if (!policy.AllowedQuestionCounts.Contains(request.QuestionCount))
            return Problem(StatusCodes.Status422UnprocessableEntity,
                $"QuestionCount {request.QuestionCount} is not permitted by policy ({string.Join(", ", policy.AllowedQuestionCounts)}).");

        if (!policy.AllowedDurationMinutes.Contains(request.DurationMinutes))
            return Problem(StatusCodes.Status422UnprocessableEntity,
                $"DurationMinutes {request.DurationMinutes} is not permitted by policy ({string.Join(", ", policy.AllowedDurationMinutes)}).");

        if (!string.IsNullOrWhiteSpace(request.Difficulty))
        {
            if (!policy.AllowDifficultyFilter)
                return Problem(StatusCodes.Status422UnprocessableEntity,
                    "Difficulty filtering is unavailable until academic difficulty calibration (OD-11) is approved.");

            if (request.Difficulty.Trim() is not ("Easy" or "Medium" or "Hard"))
                return Problem(StatusCodes.Status400BadRequest, "Difficulty must be Easy, Medium, or Hard.");
        }

        // Idempotent retry if ClientRequestId was supplied
        var clientRequestId = string.IsNullOrWhiteSpace(request.ClientRequestId) ? null : request.ClientRequestId.Trim();
        if (clientRequestId is not null)
        {
            if (clientRequestId.Length > 100)
                return Problem(StatusCodes.Status400BadRequest, "ClientRequestId cannot exceed 100 characters.");

            var existingExam = await db.XactExams
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.OwnerStudentId == student.Id && e.ClientRequestId == clientRequestId, ct);
            if (existingExam is not null)
            {
                var subjName = await db.Subjects.AsNoTracking()
                    .Where(s => s.Id == existingExam.SubjectId)
                    .Select(s => s.Name)
                    .FirstOrDefaultAsync(ct) ?? "";
                return Results.Ok(ToExamSummary(existingExam, subjName));
            }
        }

        var subject = await db.Subjects
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == request.SubjectId && s.IsActive, ct);
        if (subject is null)
            return Problem(StatusCodes.Status404NotFound, "Requested subject was not found or is inactive.");

        // Enforce curriculum stream eligibility
        var streamEligible = await db.StreamSubjects.AsNoTracking()
            .AnyAsync(ss => ss.StreamId == student.StreamId && ss.SubjectId == subject.Id && ss.Stream.IsActive, ct);
        if (!streamEligible)
            return Problem(StatusCodes.Status422UnprocessableEntity, "Subject is outside the student's A/L stream.");

        var selectedTopics = request.TopicIds?
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select(t => t.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToArray() ?? [];

        int? paperYear = null;
        string? paperCode = null;
        string? paperTitle = null;

        if (mode == "Practice")
        {
            if (!request.PaperId.HasValue || request.PaperId.Value == Guid.Empty)
                return Problem(StatusCodes.Status400BadRequest, "PaperId is required for Practice mode.");

            var paper = await db.XactPastPapers
                .AsNoTracking()
                .Include(p => p.Source)
                .FirstOrDefaultAsync(p => p.Id == request.PaperId.Value, ct);
            if (paper is null)
                return Problem(StatusCodes.Status404NotFound, "Past paper not found.");

            if (!paper.IsActive || paper.RightsStatus != "Approved" ||
                !paper.Source.IsActive || paper.Source.PermissionStatus != "Approved")
            {
                return Problem(StatusCodes.Status422UnprocessableEntity,
                    "Selected past paper or external question source does not have approved content rights (OD-07).");
            }

            if (paper.SubjectId != subject.Id || !string.Equals(paper.Medium, normalizedMedium, StringComparison.OrdinalIgnoreCase))
            {
                return Problem(StatusCodes.Status422UnprocessableEntity,
                    "Selected past paper does not match the requested subject and exact medium.");
            }

            paperYear = paper.Year;
            paperCode = paper.PaperCode;
            paperTitle = paper.Title;
        }

        // Load only strictly approved canonical concepts + exact-medium approved translation + approved answer key
        var candidatesQuery = db.XactQuestionConcepts
            .AsNoTracking()
            .Where(c => c.IsActive &&
                        c.RightsStatus == "Approved" &&
                        c.SubjectId == subject.Id &&
                        c.Source.IsActive &&
                        c.Source.PermissionStatus == "Approved");

        if (mode == "Practice" && request.PaperId.HasValue)
            candidatesQuery = candidatesQuery.Where(c => c.PastPaperId == request.PaperId.Value);

        if (selectedTopics.Length > 0)
            candidatesQuery = candidatesQuery.Where(c => selectedTopics.Contains(c.TopicId));

        if (!string.IsNullOrWhiteSpace(request.Difficulty))
            candidatesQuery = candidatesQuery.Where(c => c.Difficulty == request.Difficulty.Trim());

        var candidateConcepts = await candidatesQuery
            .Include(c => c.Translations.Where(t => t.IsActive && t.ApprovalStatus == "Approved" && t.Medium == normalizedMedium))
            .ThenInclude(t => t.AnswerKeys.Where(k => k.IsActive && k.ApprovalStatus == "Approved"))
            .ToListAsync(ct);

        // Filter & deduplicate by CanonicalQuestionKey, requiring a valid translation AND valid answer key in requestedMedium
        var eligible = new List<EligibleQuestionCandidate>();
        var seenCanonical = new HashSet<string>(StringComparer.Ordinal);

        foreach (var concept in candidateConcepts.OrderBy(c => c.CanonicalQuestionKey))
        {
            if (!seenCanonical.Add(concept.CanonicalQuestionKey))
                continue;

            var translation = concept.Translations
                .OrderByDescending(t => t.VersionNumber)
                .FirstOrDefault(t => t.IsActive && t.ApprovalStatus == "Approved" && t.Medium == normalizedMedium);
            if (translation is null)
                continue;

            var options = ParseOptions(translation.OptionsJson);
            if (options.Count < 2)
                continue;

            var answerKey = translation.AnswerKeys
                .OrderByDescending(k => k.VersionNumber)
                .FirstOrDefault(k => k.IsActive && k.ApprovalStatus == "Approved");
            if (answerKey is null)
                continue;

            if (!options.Any(o => string.Equals(o.OptionId, answerKey.CorrectOptionId, StringComparison.Ordinal)))
                continue;

            eligible.Add(new EligibleQuestionCandidate(concept, translation, answerKey, options));
        }

        if (eligible.Count < request.QuestionCount)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                title: "Insufficient eligible approved questions.",
                detail: $"Requested {request.QuestionCount} approved {normalizedMedium}-medium questions for {subject.Name}, but only {eligible.Count} eligible questions are currently available.",
                extensions: new Dictionary<string, object?>
                {
                    ["requestedCount"] = request.QuestionCount,
                    ["availableCount"] = eligible.Count,
                    ["medium"] = normalizedMedium,
                    ["subjectId"] = subject.Id,
                });
        }

        List<EligibleQuestionCandidate> chosen;
        if (mode == "Mock")
        {
            chosen = Shuffle(eligible).Take(request.QuestionCount).ToList();
        }
        else
        {
            chosen = eligible.OrderBy(e => e.Concept.CanonicalQuestionKey).Take(request.QuestionCount).ToList();
        }

        var now = clock.GetUtcNow();
        var marksPerCorrect = policy.MarksPerCorrect!.Value;
        var negativeMarks = policy.NegativeMarksPerIncorrect!.Value;
        var maxScore = marksPerCorrect * chosen.Count;

        var customTitle = string.IsNullOrWhiteSpace(request.Title) ? null : request.Title.Trim();
        if (customTitle?.Length > 200)
            customTitle = customTitle[..200];

        var title = customTitle ?? (mode == "Practice" && paperTitle is not null
            ? paperTitle
            : $"{subject.Name} ({normalizedMedium}) {mode} · {chosen.Count} Qs");

        var exam = new XactExam
        {
            Id = Guid.NewGuid(),
            ExamType = mode,
            SubjectId = subject.Id,
            Medium = normalizedMedium,
            OwnerTeacherId = null,
            OwnerStudentId = student.Id,
            Title = title,
            SourcePaperId = paperCode,
            SourcePaperYear = paperYear,
            IsTimed = request.IsTimed,
            DurationMinutes = request.DurationMinutes,
            QuestionCount = chosen.Count,
            ScoringPolicyVersion = policy.PolicyVersion,
            MarksPerCorrect = marksPerCorrect,
            NegativeMarksPerIncorrect = negativeMarks,
            MaxScore = maxScore,
            RevealPolicy = policy.RevealPolicy,
            GracePeriodSeconds = policy.GracePeriodSeconds,
            AllowDifficultyFilter = policy.AllowDifficultyFilter,
            RequestedDifficulty = string.IsNullOrWhiteSpace(request.Difficulty) ? null : request.Difficulty.Trim(),
            ClientRequestId = clientRequestId,
            Status = XactExamStatus.Published,
            CreatedAtUtc = now,
        };

        for (var i = 0; i < chosen.Count; i++)
        {
            var item = chosen[i];
            exam.Questions.Add(new XactExamQuestion
            {
                Id = Guid.NewGuid(),
                ExamId = exam.Id,
                ExternalQuestionSourceId = item.Concept.ExternalQuestionSourceId,
                ExternalQuestionId = item.Concept.CanonicalQuestionKey,
                TranslationId = item.Translation.TranslationKey,
                TranslationVersion = item.Translation.VersionNumber,
                AnswerKeyVersionId = item.AnswerKey.AnswerKeyCode,
                AnswerKeyVersion = item.AnswerKey.VersionNumber,
                TopicId = item.Concept.TopicId,
                TopicName = item.Concept.TopicName,
                Difficulty = item.Concept.Difficulty,
                SourcePaperYear = item.Concept.SourcePaperYear,
                SourceAttribution = item.Concept.Attribution,
                StemSnapshot = item.Translation.Stem,
                OptionsJsonSnapshot = JsonSerializer.Serialize(item.Options, JsonOpts),
                CorrectOptionIdSnapshot = item.AnswerKey.CorrectOptionId,
                WrittenExplanationSnapshot = item.AnswerKey.WrittenExplanation,
                Position = i + 1,
                PermittedSnapshotReference = $"{item.Concept.CanonicalQuestionKey}|T:{item.Translation.TranslationKey}v{item.Translation.VersionNumber}|K:{item.AnswerKey.AnswerKeyCode}v{item.AnswerKey.VersionNumber}",
            });
        }

        db.XactExams.Add(exam);
        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = student.UserId,
            ActionType = "XactExam:Created",
            EntityType = "XactExam",
            EntityId = exam.Id.ToString(),
            Description = $"Student created {exam.ExamType} exam '{exam.Title}' ({exam.QuestionCount} questions, medium {exam.Medium}, policy {exam.ScoringPolicyVersion}).",
            AfterData = JsonSerializer.Serialize(new
            {
                exam.ExamType,
                exam.SubjectId,
                exam.Medium,
                exam.QuestionCount,
                exam.DurationMinutes,
                exam.ScoringPolicyVersion,
                exam.RevealPolicy
            }),
            CreatedAtUtc = now,
        });

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (clientRequestId is not null)
        {
            var existingExam = await db.XactExams
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.OwnerStudentId == student.Id && e.ClientRequestId == clientRequestId, ct);
            if (existingExam is not null)
                return Results.Ok(ToExamSummary(existingExam, subject.Name));
            throw;
        }

        return Results.Created($"/api/v1/xact/exams/{exam.Id}", ToExamSummary(exam, subject.Name));
    }

    // MVP-10-002: GET /api/v1/xact/exams/{examId}
    public async Task<IResult> GetExamQuestionsAsync(
        Guid examId,
        ClaimsPrincipal principal,
        CancellationToken ct)
    {
        var student = await ResolveActiveStudentAsync(principal, ct);
        if (student is null)
            return Problem(StatusCodes.Status404NotFound, "Student profile not found.");

        var exam = await db.XactExams
            .AsNoTracking()
            .Include(e => e.Questions.OrderBy(q => q.Position))
            .FirstOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null)
            return Problem(StatusCodes.Status404NotFound, "Exam not found.");

        if (!await CanStudentAccessExamAsync(exam, student.Id, ct))
            return Results.Forbid();

        var subjectName = await db.Subjects.AsNoTracking()
            .Where(s => s.Id == exam.SubjectId)
            .Select(s => s.Name)
            .FirstOrDefaultAsync(ct) ?? "";

        return Results.Ok(new XactExamDetailResponse(
            ExamId: exam.Id,
            ExamType: exam.ExamType,
            Title: exam.Title,
            SubjectId: exam.SubjectId,
            SubjectName: subjectName,
            Medium: exam.Medium,
            QuestionCount: exam.QuestionCount,
            DurationMinutes: exam.DurationMinutes,
            IsTimed: exam.IsTimed,
            MarksPerCorrect: exam.MarksPerCorrect,
            NegativeMarksPerIncorrect: exam.NegativeMarksPerIncorrect,
            MaxScore: exam.MaxScore,
            ScoringPolicyVersion: exam.ScoringPolicyVersion,
            RevealPolicy: exam.RevealPolicy,
            Status: exam.Status.ToString(),
            CreatedAtUtc: exam.CreatedAtUtc,
            Questions: exam.Questions.OrderBy(q => q.Position).Select(ToQuestionDto).ToList()));
    }

    // MVP-10-003: POST /api/v1/xact/exams/{examId}/attempts
    public async Task<IResult> StartOrResumeAttemptAsync(
        Guid examId,
        ClaimsPrincipal principal,
        CancellationToken ct)
    {
        var student = await ResolveActiveStudentAsync(principal, ct);
        if (student is null)
            return Problem(StatusCodes.Status404NotFound, "Student profile not found.");

        return await ExecuteSerializedAsync(async () =>
        {
            var exam = await db.XactExams
                .Include(e => e.Questions.OrderBy(q => q.Position))
                .FirstOrDefaultAsync(e => e.Id == examId, ct);
            if (exam is null)
                return Problem(StatusCodes.Status404NotFound, "Exam not found.");

            if (!await CanStudentAccessExamAsync(exam, student.Id, ct))
                return Results.Forbid();

            if (exam.Status != XactExamStatus.Published || exam.Questions.Count == 0)
                return Problem(StatusCodes.Status409Conflict, "Exam is not available for attempts.");

            var now = clock.GetUtcNow();
            var attempts = await db.XactAttempts
                .Include(a => a.Answers)
                .Where(a => a.ExamId == examId && a.StudentId == student.Id)
                .OrderByDescending(a => a.StartedAtUtc)
                .ThenByDescending(a => a.Id)
                .ToListAsync(ct);

            var active = attempts.FirstOrDefault(a => a.Status == XactAttemptStatus.InProgress);
            if (active is not null)
            {
                if (IsPastDeadline(active, exam, now))
                {
                    await FinalizeAttemptCoreAsync(active, exam, now, isAutoExpire: true, ct);
                }
                else
                {
                    var subjectName = await GetSubjectNameAsync(exam.SubjectId, ct);
                    return Results.Ok(ToAttemptStateResponse(active, exam, subjectName, now, resumed: true));
                }
            }

            var policy = policyOptions.Value;
            if (!policy.AllowUnlimitedAttempts && policy.MaxAttemptsPerExam.HasValue && attempts.Count >= policy.MaxAttemptsPerExam.Value)
            {
                return Problem(StatusCodes.Status409Conflict,
                    $"Maximum attempts ({policy.MaxAttemptsPerExam.Value}) reached for this exam.");
            }

            var deadline = exam.DeadlineFrom(now);
            var created = new XactAttempt
            {
                Id = Guid.NewGuid(),
                ExamId = exam.Id,
                StudentId = student.Id,
                StartedAtUtc = now,
                DeadlineAtUtc = deadline,
                Status = XactAttemptStatus.InProgress,
                MaxScore = exam.MaxScore,
                PolicyVersionSnapshot = exam.ScoringPolicyVersion,
                CorrectCount = 0,
                IncorrectCount = 0,
                UnansweredCount = exam.Questions.Count,
            };

            db.XactAttempts.Add(created);
            await db.SaveChangesAsync(ct);

            var subjName = await GetSubjectNameAsync(exam.SubjectId, ct);
            return Results.Created(
                $"/api/v1/xact/attempts/{created.Id}",
                ToAttemptStateResponse(created, exam, subjName, now, resumed: false));
        }, ct);
    }

    // MVP-10-004: GET /api/v1/xact/attempts/{attemptId}
    public async Task<IResult> GetAttemptStateAsync(
        Guid attemptId,
        ClaimsPrincipal principal,
        CancellationToken ct)
    {
        var student = await ResolveActiveStudentAsync(principal, ct);
        if (student is null)
            return Problem(StatusCodes.Status404NotFound, "Student profile not found.");

        var attempt = await db.XactAttempts
            .Include(a => a.Answers)
            .Include(a => a.Exam)
            .ThenInclude(e => e.Questions.OrderBy(q => q.Position))
            .FirstOrDefaultAsync(a => a.Id == attemptId, ct);
        if (attempt is null)
            return Problem(StatusCodes.Status404NotFound, "Attempt not found.");

        if (attempt.StudentId != student.Id)
            return Results.Forbid();

        var now = clock.GetUtcNow();
        if (attempt.Status == XactAttemptStatus.InProgress && IsPastDeadline(attempt, attempt.Exam, now))
        {
            await FinalizeAttemptCoreAsync(attempt, attempt.Exam, now, isAutoExpire: true, ct);
        }

        var subjectName = await GetSubjectNameAsync(attempt.Exam.SubjectId, ct);
        return Results.Ok(ToAttemptStateResponse(attempt, attempt.Exam, subjectName, now, resumed: attempt.Status == XactAttemptStatus.InProgress));
    }

    // MVP-10-005: PUT /api/v1/xact/attempts/{attemptId}/answers/{questionId}
    public async Task<IResult> SaveAnswerAsync(
        Guid attemptId,
        Guid questionId,
        ClaimsPrincipal principal,
        SaveXactAnswerRequest request,
        CancellationToken ct)
    {
        var student = await ResolveActiveStudentAsync(principal, ct);
        if (student is null)
            return Problem(StatusCodes.Status404NotFound, "Student profile not found.");

        var selectedOptionId = string.IsNullOrWhiteSpace(request.SelectedOptionId)
            ? null
            : request.SelectedOptionId.Trim();
        var idempotencyKey = string.IsNullOrWhiteSpace(request.IdempotencyKey)
            ? null
            : request.IdempotencyKey.Trim();
        if (idempotencyKey?.Length > 100)
            return Problem(StatusCodes.Status400BadRequest, "IdempotencyKey cannot exceed 100 characters.");

        return await ExecuteSerializedAsync(async () =>
        {
            var attempt = await db.XactAttempts
                .Include(a => a.Answers)
                .Include(a => a.Exam)
                .ThenInclude(e => e.Questions)
                .FirstOrDefaultAsync(a => a.Id == attemptId, ct);
            if (attempt is null)
                return Problem(StatusCodes.Status404NotFound, "Attempt not found.");

            if (attempt.StudentId != student.Id)
                return Results.Forbid();

            var question = attempt.Exam.Questions.FirstOrDefault(q => q.Id == questionId);
            if (question is null)
                return Problem(StatusCodes.Status404NotFound, "Question does not belong to this exam.");

            if (selectedOptionId is not null)
            {
                var options = ParseOptions(question.OptionsJsonSnapshot);
                if (!options.Any(o => string.Equals(o.OptionId, selectedOptionId, StringComparison.Ordinal)))
                    return Problem(StatusCodes.Status400BadRequest, "SelectedOptionId is not a valid option for this question.");
            }

            var now = clock.GetUtcNow();
            if (attempt.Status != XactAttemptStatus.InProgress)
                return Problem(StatusCodes.Status409Conflict, $"Answers cannot be modified while attempt status is '{attempt.Status}'.");

            if (IsPastDeadline(attempt, attempt.Exam, now))
            {
                await FinalizeAttemptCoreAsync(attempt, attempt.Exam, now, isAutoExpire: true, ct);
                return Problem(StatusCodes.Status409Conflict, "Attempt deadline has expired. Late answers are rejected.");
            }

            var existing = attempt.Answers.FirstOrDefault(ans => ans.ExamQuestionId == questionId);
            if (existing is not null)
            {
                if (idempotencyKey is not null && string.Equals(existing.LastIdempotencyKey, idempotencyKey, StringComparison.Ordinal))
                {
                    return Results.Ok(new XactSaveAnswerResponse(
                        attempt.Id, questionId, existing.SelectedOption, existing.SavedAtUtc, existing.LastClientSequence, IgnoredStaleRetry: false));
                }

                if (request.ClientSequence.HasValue && request.ClientSequence.Value < existing.LastClientSequence)
                {
                    return Results.Ok(new XactSaveAnswerResponse(
                        attempt.Id, questionId, existing.SelectedOption, existing.SavedAtUtc, existing.LastClientSequence, IgnoredStaleRetry: true));
                }

                existing.SelectedOption = selectedOptionId;
                existing.SavedAtUtc = now;
                existing.LastClientSequence = request.ClientSequence ?? (existing.LastClientSequence + 1);
                existing.LastIdempotencyKey = idempotencyKey;
            }
            else
            {
                existing = new XactAttemptAnswer
                {
                    Id = Guid.NewGuid(),
                    AttemptId = attempt.Id,
                    ExamQuestionId = questionId,
                    SelectedOption = selectedOptionId,
                    SavedAtUtc = now,
                    LastClientSequence = request.ClientSequence ?? 1,
                    LastIdempotencyKey = idempotencyKey,
                };
                db.XactAttemptAnswers.Add(existing);
            }

            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Problem(StatusCodes.Status409Conflict, "Attempt state changed concurrently; reload attempt.");
            }

            return Results.Ok(new XactSaveAnswerResponse(
                attempt.Id, questionId, existing.SelectedOption, existing.SavedAtUtc, existing.LastClientSequence, IgnoredStaleRetry: false));
        }, ct);
    }

    // MVP-10-006: POST /api/v1/xact/attempts/{attemptId}/submit
    public async Task<IResult> SubmitAttemptAsync(
        Guid attemptId,
        ClaimsPrincipal principal,
        CancellationToken ct)
    {
        var student = await ResolveActiveStudentAsync(principal, ct);
        if (student is null)
            return Problem(StatusCodes.Status404NotFound, "Student profile not found.");

        return await ExecuteSerializedAsync(async () =>
        {
            var attempt = await db.XactAttempts
                .Include(a => a.Answers)
                .Include(a => a.Exam)
                .ThenInclude(e => e.Questions.OrderBy(q => q.Position))
                .FirstOrDefaultAsync(a => a.Id == attemptId, ct);
            if (attempt is null)
                return Problem(StatusCodes.Status404NotFound, "Attempt not found.");

            if (attempt.StudentId != student.Id)
                return Results.Forbid();

            var now = clock.GetUtcNow();
            if (attempt.Status is XactAttemptStatus.Submitted or XactAttemptStatus.AutoSubmitted or XactAttemptStatus.TimedOut)
            {
                // Idempotent repeat submit: never recompute or overwrite final result
                var existingSubject = await GetSubjectNameAsync(attempt.Exam.SubjectId, ct);
                return Results.Ok(BuildResultResponse(attempt, attempt.Exam, existingSubject));
            }

            if (attempt.Status == XactAttemptStatus.Cancelled)
                return Problem(StatusCodes.Status409Conflict, "Cancelled attempts cannot be submitted.");

            var pastDeadline = IsPastDeadline(attempt, attempt.Exam, now);
            await FinalizeAttemptCoreAsync(attempt, attempt.Exam, now, isAutoExpire: pastDeadline, ct);

            var subjectName = await GetSubjectNameAsync(attempt.Exam.SubjectId, ct);
            return Results.Ok(BuildResultResponse(attempt, attempt.Exam, subjectName));
        }, ct);
    }

    // MVP-10-007: GET /api/v1/xact/attempts/{attemptId}/result
    public async Task<IResult> GetAttemptResultAsync(
        Guid attemptId,
        ClaimsPrincipal principal,
        CancellationToken ct)
    {
        var student = await ResolveActiveStudentAsync(principal, ct);
        if (student is null)
            return Problem(StatusCodes.Status404NotFound, "Student profile not found.");

        var attempt = await db.XactAttempts
            .Include(a => a.Answers)
            .Include(a => a.Exam)
            .ThenInclude(e => e.Questions.OrderBy(q => q.Position))
            .FirstOrDefaultAsync(a => a.Id == attemptId, ct);
        if (attempt is null)
            return Problem(StatusCodes.Status404NotFound, "Attempt not found.");

        if (attempt.StudentId != student.Id)
            return Results.Forbid();

        var now = clock.GetUtcNow();
        if (attempt.Status == XactAttemptStatus.InProgress)
        {
            if (IsPastDeadline(attempt, attempt.Exam, now))
            {
                await FinalizeAttemptCoreAsync(attempt, attempt.Exam, now, isAutoExpire: true, ct);
            }
            else
            {
                return Problem(StatusCodes.Status409Conflict, "Attempt is still in progress. Submit before viewing results.");
            }
        }

        if (attempt.Status == XactAttemptStatus.Cancelled)
            return Problem(StatusCodes.Status409Conflict, "Cancelled attempts have no scored result.");

        var subjectName = await GetSubjectNameAsync(attempt.Exam.SubjectId, ct);
        return Results.Ok(BuildResultResponse(attempt, attempt.Exam, subjectName));
    }

    // MVP-10-008: GET /api/v1/xact/me/attempts
    public async Task<IResult> ListMyAttemptsAsync(
        ClaimsPrincipal principal,
        int? page,
        int? pageSize,
        string? status,
        Guid? subjectId,
        CancellationToken ct)
    {
        var student = await ResolveActiveStudentAsync(principal, ct);
        if (student is null)
            return Problem(StatusCodes.Status404NotFound, "Student profile not found.");

        var p = page ?? 1;
        var ps = pageSize ?? 20;
        if (p < 1 || ps < 1 || ps > 50)
            return Problem(StatusCodes.Status400BadRequest, "page must be >= 1 and pageSize must be between 1 and 50.");

        var query = db.XactAttempts
            .AsNoTracking()
            .Where(a => a.StudentId == student.Id);

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<XactAttemptStatus>(status.Trim(), true, out var parsedStatus))
                return Problem(StatusCodes.Status400BadRequest, "Invalid attempt status filter.");
            query = query.Where(a => a.Status == parsedStatus);
        }

        if (subjectId.HasValue)
            query = query.Where(a => a.Exam.SubjectId == subjectId.Value);

        var totalCount = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(a => a.StartedAtUtc)
            .ThenByDescending(a => a.Id)
            .Skip((p - 1) * ps)
            .Take(ps)
            .Select(a => new
            {
                a.Id,
                a.ExamId,
                a.Exam.Title,
                a.Exam.ExamType,
                a.Exam.SubjectId,
                a.Exam.Medium,
                a.Status,
                a.Score,
                a.MaxScore,
                a.Exam.QuestionCount,
                a.CorrectCount,
                a.IncorrectCount,
                a.UnansweredCount,
                a.StartedAtUtc,
                a.DeadlineAtUtc,
                a.SubmittedAtUtc
            })
            .ToListAsync(ct);

        var subjIds = rows.Select(r => r.SubjectId).Distinct().ToList();
        var subjectNames = await db.Subjects.AsNoTracking()
            .Where(s => subjIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => s.Name, ct);

        var items = rows.Select(r => new XactAttemptHistoryItemResponse(
            AttemptId: r.Id,
            ExamId: r.ExamId,
            ExamTitle: r.Title,
            ExamType: r.ExamType,
            SubjectId: r.SubjectId,
            SubjectName: subjectNames.GetValueOrDefault(r.SubjectId, ""),
            Medium: r.Medium,
            Status: r.Status.ToString(),
            Score: r.Score,
            MaxScore: r.MaxScore,
            QuestionCount: r.QuestionCount,
            CorrectCount: r.CorrectCount,
            IncorrectCount: r.IncorrectCount,
            UnansweredCount: r.UnansweredCount,
            StartedAtUtc: r.StartedAtUtc,
            DeadlineAtUtc: r.DeadlineAtUtc,
            SubmittedAtUtc: r.SubmittedAtUtc)).ToList();

        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)ps);
        return Results.Ok(new XactPagedResult<XactAttemptHistoryItemResponse>(items, p, ps, totalCount, totalPages));
    }

    private async Task FinalizeAttemptCoreAsync(
        XactAttempt attempt,
        XactExam exam,
        DateTimeOffset now,
        bool isAutoExpire,
        CancellationToken ct)
    {
        var policy = policyOptions.Value;
        var expireBehavior = policy.ExpireBehavior;

        var orderedQuestions = exam.Questions.OrderBy(q => q.Position).ToList();
        var answerByQuestionId = attempt.Answers.ToDictionary(a => a.ExamQuestionId);

        if (isAutoExpire && string.Equals(expireBehavior, "ExpireWithoutScoring", StringComparison.Ordinal))
        {
            attempt.Status = XactAttemptStatus.TimedOut;
            attempt.SubmittedAtUtc = attempt.DeadlineAtUtc;
            attempt.Score = 0m;
            attempt.MaxScore = exam.MaxScore;
            attempt.CorrectCount = 0;
            attempt.IncorrectCount = 0;
            attempt.UnansweredCount = orderedQuestions.Count;
            attempt.PolicyVersionSnapshot = exam.ScoringPolicyVersion;
        }
        else
        {
            var correct = 0;
            var incorrect = 0;
            var unanswered = 0;
            decimal score = 0m;

            var topicStats = new Dictionary<string, (string Name, int Total, int Correct, int Incorrect, int Unanswered)>(StringComparer.Ordinal);

            foreach (var q in orderedQuestions)
            {
                if (!topicStats.TryGetValue(q.TopicId, out var ts))
                    ts = (q.TopicName, 0, 0, 0, 0);

                answerByQuestionId.TryGetValue(q.Id, out var ans);
                var selected = ans?.SelectedOption;

                if (string.IsNullOrWhiteSpace(selected))
                {
                    unanswered++;
                    if (ans is not null) ans.IsCorrect = null;
                    ts = (ts.Name, ts.Total + 1, ts.Correct, ts.Incorrect, ts.Unanswered + 1);
                }
                else if (string.Equals(selected, q.CorrectOptionIdSnapshot, StringComparison.Ordinal))
                {
                    correct++;
                    score += exam.MarksPerCorrect;
                    if (ans is not null) ans.IsCorrect = true;
                    ts = (ts.Name, ts.Total + 1, ts.Correct + 1, ts.Incorrect, ts.Unanswered);
                }
                else
                {
                    incorrect++;
                    score -= exam.NegativeMarksPerIncorrect;
                    if (ans is not null) ans.IsCorrect = false;
                    ts = (ts.Name, ts.Total + 1, ts.Correct, ts.Incorrect + 1, ts.Unanswered);
                }

                topicStats[q.TopicId] = ts;
            }

            var breakdown = topicStats.Select(kvp => new XactTopicBreakdownDto(
                TopicId: kvp.Key,
                TopicName: kvp.Value.Name,
                TotalQuestions: kvp.Value.Total,
                CorrectCount: kvp.Value.Correct,
                IncorrectCount: kvp.Value.Incorrect,
                UnansweredCount: kvp.Value.Unanswered,
                AccuracyPercent: kvp.Value.Total > 0 ? Math.Round(kvp.Value.Correct * 100m / kvp.Value.Total, 2) : null,
                InsufficientSample: kvp.Value.Total < 3)).ToList();

            attempt.Status = isAutoExpire ? XactAttemptStatus.AutoSubmitted : XactAttemptStatus.Submitted;
            attempt.SubmittedAtUtc = isAutoExpire && attempt.DeadlineAtUtc < now ? attempt.DeadlineAtUtc : now;
            attempt.Score = Math.Round(score, 2);
            attempt.MaxScore = exam.MaxScore;
            attempt.CorrectCount = correct;
            attempt.IncorrectCount = incorrect;
            attempt.UnansweredCount = unanswered;
            attempt.PolicyVersionSnapshot = exam.ScoringPolicyVersion;
            attempt.ScoringSummaryJson = JsonSerializer.Serialize(breakdown, JsonOpts);
        }

        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = null,
            ActionType = isAutoExpire ? "XactAttempt:AutoFinalized" : "XactAttempt:Submitted",
            EntityType = "XactAttempt",
            EntityId = attempt.Id.ToString(),
            Description = $"Attempt finalized with status {attempt.Status}. Score: {attempt.Score}/{attempt.MaxScore} (C:{attempt.CorrectCount}, I:{attempt.IncorrectCount}, U:{attempt.UnansweredCount}). Policy: {attempt.PolicyVersionSnapshot}.",
            CreatedAtUtc = now,
        });

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            logger.LogInformation("Concurrent attempt finalization detected for Attempt {AttemptId}", attempt.Id);
            await db.Entry(attempt).ReloadAsync(ct);
        }
    }

    private XactAttemptResultResponse BuildResultResponse(
        XactAttempt attempt,
        XactExam exam,
        string subjectName)
    {
        var revealExplanations = string.Equals(exam.RevealPolicy, "ScoreAndExplanationsAfterSubmit", StringComparison.Ordinal);
        var orderedQuestions = exam.Questions.OrderBy(q => q.Position).ToList();
        var answerByQuestionId = attempt.Answers.ToDictionary(a => a.ExamQuestionId);

        IReadOnlyList<XactTopicBreakdownDto> breakdown;
        if (!string.IsNullOrWhiteSpace(attempt.ScoringSummaryJson))
        {
            breakdown = JsonSerializer.Deserialize<List<XactTopicBreakdownDto>>(attempt.ScoringSummaryJson, JsonOpts) ?? [];
        }
        else
        {
            breakdown = [];
        }

        var end = attempt.SubmittedAtUtc ?? attempt.DeadlineAtUtc;
        var durationSeconds = Math.Max(0, (long)Math.Round((end - attempt.StartedAtUtc).TotalSeconds));
        var accuracy = orderedQuestions.Count > 0
            ? Math.Round(attempt.CorrectCount * 100m / orderedQuestions.Count, 2)
            : (decimal?)null;

        var reviewQuestions = orderedQuestions.Select(q =>
        {
            answerByQuestionId.TryGetValue(q.Id, out var ans);
            return new XactResultQuestionReviewDto(
                ExamQuestionId: q.Id,
                Position: q.Position,
                TopicId: q.TopicId,
                TopicName: q.TopicName,
                SourcePaperYear: q.SourcePaperYear,
                SourceAttribution: q.SourceAttribution,
                Stem: q.StemSnapshot,
                Options: ParseOptions(q.OptionsJsonSnapshot),
                SelectedOptionId: ans?.SelectedOption,
                CorrectOptionId: revealExplanations ? q.CorrectOptionIdSnapshot : null,
                IsCorrect: ans?.IsCorrect,
                WrittenExplanation: revealExplanations ? q.WrittenExplanationSnapshot : null);
        }).ToList();

        return new XactAttemptResultResponse(
            AttemptId: attempt.Id,
            ExamId: exam.Id,
            ExamTitle: exam.Title,
            ExamType: exam.ExamType,
            SubjectId: exam.SubjectId,
            SubjectName: subjectName,
            Medium: exam.Medium,
            Status: attempt.Status.ToString(),
            Score: attempt.Score,
            MaxScore: attempt.MaxScore,
            AccuracyPercent: accuracy,
            TotalQuestions: orderedQuestions.Count,
            CorrectCount: attempt.CorrectCount,
            IncorrectCount: attempt.IncorrectCount,
            UnansweredCount: attempt.UnansweredCount,
            DurationTakenSeconds: durationSeconds,
            StartedAtUtc: attempt.StartedAtUtc,
            DeadlineAtUtc: attempt.DeadlineAtUtc,
            SubmittedAtUtc: attempt.SubmittedAtUtc,
            ScoringPolicyVersion: attempt.PolicyVersionSnapshot,
            RevealPolicy: exam.RevealPolicy,
            ExplanationsRevealed: revealExplanations,
            TopicBreakdown: breakdown,
            Questions: reviewQuestions);
    }

    private XactAttemptStateResponse ToAttemptStateResponse(
        XactAttempt attempt,
        XactExam exam,
        string subjectName,
        DateTimeOffset now,
        bool resumed)
    {
        var remainingSeconds = attempt.Status == XactAttemptStatus.InProgress
            ? Math.Max(0, (long)Math.Floor((attempt.DeadlineAtUtc - now).TotalSeconds))
            : 0;

        return new XactAttemptStateResponse(
            AttemptId: attempt.Id,
            ExamId: exam.Id,
            ExamTitle: exam.Title,
            ExamType: exam.ExamType,
            SubjectId: exam.SubjectId,
            SubjectName: subjectName,
            Medium: exam.Medium,
            Status: attempt.Status.ToString(),
            Resumed: resumed,
            IsTimed: exam.IsTimed,
            DurationMinutes: exam.DurationMinutes,
            GracePeriodSeconds: exam.GracePeriodSeconds,
            StartedAtUtc: attempt.StartedAtUtc,
            DeadlineAtUtc: attempt.DeadlineAtUtc,
            ServerNowUtc: now,
            RemainingSeconds: remainingSeconds,
            SubmittedAtUtc: attempt.SubmittedAtUtc,
            Questions: exam.Questions.OrderBy(q => q.Position).Select(ToQuestionDto).ToList(),
            SavedAnswers: attempt.Answers
                .OrderBy(a => a.SavedAtUtc)
                .Select(a => new XactSavedAnswerDto(a.ExamQuestionId, a.SelectedOption, a.SavedAtUtc, a.LastClientSequence))
                .ToList());
    }

    private static XactExamQuestionDto ToQuestionDto(XactExamQuestion q) => new(
        ExamQuestionId: q.Id,
        Position: q.Position,
        ExternalQuestionId: q.ExternalQuestionId,
        TopicId: q.TopicId,
        TopicName: q.TopicName,
        Difficulty: q.Difficulty,
        SourcePaperYear: q.SourcePaperYear,
        SourceAttribution: q.SourceAttribution,
        Stem: q.StemSnapshot,
        Options: ParseOptions(q.OptionsJsonSnapshot));

    private static XactExamSummaryResponse ToExamSummary(XactExam exam, string subjectName) => new(
        ExamId: exam.Id,
        ExamType: exam.ExamType,
        Title: exam.Title,
        SubjectId: exam.SubjectId,
        SubjectName: subjectName,
        Medium: exam.Medium,
        QuestionCount: exam.QuestionCount,
        DurationMinutes: exam.DurationMinutes,
        IsTimed: exam.IsTimed,
        MarksPerCorrect: exam.MarksPerCorrect,
        NegativeMarksPerIncorrect: exam.NegativeMarksPerIncorrect,
        MaxScore: exam.MaxScore,
        ScoringPolicyVersion: exam.ScoringPolicyVersion,
        RevealPolicy: exam.RevealPolicy,
        Status: exam.Status.ToString(),
        CreatedAtUtc: exam.CreatedAtUtc);

    private static bool IsPastDeadline(XactAttempt attempt, XactExam exam, DateTimeOffset now) =>
        exam.IsTimed && now > attempt.DeadlineAtUtc.AddSeconds(exam.GracePeriodSeconds);

    private async Task<bool> CanStudentAccessExamAsync(XactExam exam, Guid studentId, CancellationToken ct)
    {
        if (exam.OwnerStudentId.HasValue)
            return exam.OwnerStudentId.Value == studentId;

        // Teacher-assigned exam path: must have an explicit XactAssignmentStudent record
        return await db.XactAssignmentStudents.AsNoTracking()
            .AnyAsync(s => s.StudentId == studentId && s.Assignment.ExamId == exam.Id, ct);
    }

    private async Task<StudentProfile?> ResolveActiveStudentAsync(ClaimsPrincipal principal, CancellationToken ct)
    {
        if (!Guid.TryParse(principal.FindFirstValue("sub"), out var userId))
            return null;

        var active = await db.Users.AsNoTracking()
            .AnyAsync(u => u.Id == userId && u.IsActive && u.SuspendedAtUtc == null, ct);
        if (!active)
            return null;

        return await db.StudentProfiles.AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == userId, ct);
    }

    private async Task<string> GetSubjectNameAsync(Guid subjectId, CancellationToken ct) =>
        await db.Subjects.AsNoTracking()
            .Where(s => s.Id == subjectId)
            .Select(s => s.Name)
            .FirstOrDefaultAsync(ct) ?? "";

    private static string NormalizeMedium(string raw) =>
        raw.Trim().ToLowerInvariant() switch
        {
            "tamil" => "Tamil",
            "sinhala" => "Sinhala",
            "english" => "English",
            _ => raw.Trim(),
        };

    private static IReadOnlyList<XactOptionDto> ParseOptions(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<List<XactOptionDto>>(json, JsonOpts) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private static List<T> Shuffle<T>(List<T> source)
    {
        var copy = new List<T>(source);
        for (var i = copy.Count - 1; i > 0; i--)
        {
            var j = Random.Shared.Next(i + 1);
            (copy[i], copy[j]) = (copy[j], copy[i]);
        }
        return copy;
    }

    private async Task<IResult> ExecuteSerializedAsync(Func<Task<IResult>> action, CancellationToken ct)
    {
        await AttemptLock.WaitAsync(ct);
        try
        {
            IDbContextTransaction? tx = null;
            if (db.Database.IsRelational())
                tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

            try
            {
                var result = await action();
                if (tx is not null)
                    await tx.CommitAsync(ct);
                return result;
            }
            catch
            {
                if (tx is not null)
                    await tx.RollbackAsync(ct);
                throw;
            }
            finally
            {
                if (tx is not null)
                    await tx.DisposeAsync();
            }
        }
        finally
        {
            AttemptLock.Release();
        }
    }

    private static IResult Problem(int statusCode, string detail) =>
        Results.Problem(statusCode: statusCode, detail: detail);

    private sealed record EligibleQuestionCandidate(
        URGuru.Modules.QuestionBank.Domain.XactQuestionConcept Concept,
        URGuru.Modules.QuestionBank.Domain.XactQuestionTranslation Translation,
        URGuru.Modules.QuestionBank.Domain.XactAnswerKeyVersion AnswerKey,
        IReadOnlyList<XactOptionDto> Options);
}

internal static class XactExamExtensions
{
    public static DateTimeOffset DeadlineFrom(this XactExam exam, DateTimeOffset startUtc) =>
        startUtc.AddMinutes(exam.DurationMinutes);
}
