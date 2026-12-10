using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.Modules.Assessment.Domain;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Profiles.Domain;
using URGuru.Modules.QuestionBank.Domain;

namespace URGuru.Api.Xact;

public sealed partial class XactTeacherService(
    URGuruDbContext db,
    XactSourceService sourceService,
    TimeProvider clock)
{
    public const string TeacherPaperExamType = "TeacherPaper";
    public const int MaxQuestionsPerPaper = 100;
    public const int MaxDurationMinutes = 300;
    public const int MaxRecipientsPerAssignment = 200;

    private static readonly Dictionary<string, string> SupportedMediums = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Tamil"] = "Tamil",
        ["Sinhala"] = "Sinhala",
        ["English"] = "English"
    };

    [GeneratedRegex(@"^[A-Za-z0-9._:\-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex ExternalQuestionIdPattern();

    private static Guid UserId(ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id
            : Guid.Empty;

    private static bool TryParseNamedEnum<T>(string? value, out T parsed) where T : struct, Enum =>
        Enum.TryParse(value, true, out parsed) &&
        Enum.GetNames<T>().Any(n => n.Equals(value, StringComparison.OrdinalIgnoreCase));

    private static IResult Bad(string detail) =>
        Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Invalid XACT teacher request", detail: detail);

    private static IResult Conflict(string detail) =>
        Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Conflict", detail: detail);

    private async Task<(TeacherProfile? Profile, IResult? Error)> ResolveApprovedTeacherAsync(
        ClaimsPrincipal principal,
        CancellationToken ct)
    {
        var userId = UserId(principal);
        if (userId == Guid.Empty)
        {
            return (null, Results.Unauthorized());
        }

        var teacher = await db.TeacherProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.UserId == userId, ct);

        if (teacher is null)
        {
            return (null, Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Teacher profile not found."));
        }

        if (teacher.VerificationStatus != VerificationStatus.Approved)
        {
            return (null, Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Forbidden",
                detail: "Only approved teachers can manage XACT teacher papers and assignments."));
        }

        return (teacher, null);
    }

    private async Task<(StudentProfile? Profile, IResult? Error)> ResolveStudentAsync(
        ClaimsPrincipal principal,
        CancellationToken ct)
    {
        var userId = UserId(principal);
        if (userId == Guid.Empty)
        {
            return (null, Results.Unauthorized());
        }

        var student = await db.StudentProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == userId, ct);

        if (student is null)
        {
            return (null, Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Student profile not found."));
        }

        return (student, null);
    }

    // MVP-11-001: POST /api/v1/xact/teacher/papers
    public async Task<IResult> CreatePaperAsync(
        ClaimsPrincipal principal,
        CreateTeacherPaperRequest? request,
        CancellationToken ct)
    {
        if (request is null)
        {
            return Bad("Request body is required.");
        }

        var (teacher, authError) = await ResolveApprovedTeacherAsync(principal, ct);
        if (authError is not null) return authError;

        var title = request.Title?.Trim();
        if (string.IsNullOrEmpty(title) || title.Length > 200)
        {
            return Bad("Title is required and must be between 1 and 200 characters.");
        }

        if (request.SubjectId == Guid.Empty)
        {
            return Bad("A valid subjectId is required.");
        }

        if (string.IsNullOrWhiteSpace(request.Medium) ||
            !SupportedMediums.TryGetValue(request.Medium.Trim(), out var normalizedMedium))
        {
            return Bad("Medium must be Tamil, Sinhala, or English.");
        }

        if (request.DurationMinutes is < 1 or > MaxDurationMinutes)
        {
            return Bad($"DurationMinutes must be between 1 and {MaxDurationMinutes}.");
        }

        if (request.Questions is null || request.Questions.Count == 0 || request.Questions.Count > MaxQuestionsPerPaper)
        {
            return Bad($"Questions must contain between 1 and {MaxQuestionsPerPaper} items.");
        }

        var subject = await db.Subjects
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == request.SubjectId && s.IsActive, ct);
        if (subject is null)
        {
            return Bad("Selected subject does not exist or is inactive.");
        }

        // Enforce BRD 8.3 authorized-subject scope when the teacher has declared application subjects.
        var teacherSubjects = await db.TeacherApplicationSubjects
            .AsNoTracking()
            .Where(s => s.TeacherProfileId == teacher!.Id)
            .Select(s => s.SubjectId)
            .ToListAsync(ct);

        if (teacherSubjects.Count > 0 && !teacherSubjects.Contains(subject.Id))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Forbidden",
                detail: "You are not authorized to author XACT papers for this subject.");
        }

        var sourcesByCode = new Dictionary<string, ExternalQuestionSource>(StringComparer.OrdinalIgnoreCase);
        var seenQuestions = new HashSet<(Guid SourceId, string QuestionId)>();
        var examId = Guid.NewGuid();
        var examQuestions = new List<XactExamQuestion>(request.Questions.Count);
        var responseQuestions = new List<TeacherPaperQuestionResponse>(request.Questions.Count);

        for (var i = 0; i < request.Questions.Count; i++)
        {
            var item = request.Questions[i];
            var extId = item?.ExternalQuestionId?.Trim();
            if (string.IsNullOrEmpty(extId) || extId.Length > 100 || !ExternalQuestionIdPattern().IsMatch(extId))
            {
                return Bad($"Question at position {i + 1} has an invalid externalQuestionId.");
            }

            var providerCode = string.IsNullOrWhiteSpace(item!.ProviderCode)
                ? XactSourceService.DefaultProviderCode
                : item.ProviderCode.Trim().ToUpperInvariant();

            if (!sourcesByCode.TryGetValue(providerCode, out var source))
            {
                source = await sourceService.ResolveActiveSourceAsync(providerCode, ct);
                if (source is null)
                {
                    return Bad($"External question source '{providerCode}' is not available or inactive.");
                }
                sourcesByCode[providerCode] = source;
            }

            // Respect Module 09 content caching restrictions (ReferenceOnly prohibits snapshot persistence).
            var snapshotRef = item.PermittedSnapshotReference?.Trim();
            if (!string.IsNullOrEmpty(snapshotRef))
            {
                if (snapshotRef.Length > 500)
                {
                    return Bad($"Question at position {i + 1} permittedSnapshotReference cannot exceed 500 characters.");
                }

                if (string.Equals(source.AllowedCachingPolicy, "ReferenceOnly", StringComparison.OrdinalIgnoreCase))
                {
                    return Bad($"Source '{source.ProviderCode}' enforces ReferenceOnly caching policy; snapshot references are not permitted.");
                }
            }
            else
            {
                snapshotRef = null;
            }

            if (!seenQuestions.Add((source.Id, extId)))
            {
                return Bad($"Duplicate external question reference '{extId}' from provider '{source.ProviderCode}' is not allowed in the same paper.");
            }

            var (exists, stem, options) = await sourceService.TryResolveSafeQuestionPreviewAsync(extId, ct);
            if (!exists)
            {
                return Bad($"External question '{extId}' could not be verified with provider '{source.ProviderCode}'.");
            }

            var questionEntity = new XactExamQuestion
            {
                Id = Guid.NewGuid(),
                ExamId = examId,
                ExternalQuestionSourceId = source.Id,
                ExternalQuestionId = extId,
                Position = i + 1,
                PermittedSnapshotReference = snapshotRef
            };

            examQuestions.Add(questionEntity);
            responseQuestions.Add(new TeacherPaperQuestionResponse(
                ExamQuestionId: questionEntity.Id,
                Position: questionEntity.Position,
                ExternalQuestionSourceId: source.Id,
                ProviderCode: source.ProviderCode,
                AllowedCachingPolicy: source.AllowedCachingPolicy,
                ExternalQuestionId: questionEntity.ExternalQuestionId,
                PermittedSnapshotReference: questionEntity.PermittedSnapshotReference,
                Stem: stem,
                Options: options));
        }

        var now = clock.GetUtcNow();
        var exam = new XactExam
        {
            Id = examId,
            ExamType = TeacherPaperExamType,
            SubjectId = subject.Id,
            Medium = normalizedMedium,
            OwnerTeacherId = teacher!.Id,
            Title = title,
            DurationMinutes = request.DurationMinutes,
            QuestionCount = examQuestions.Count,
            Status = request.Publish ? XactExamStatus.Published : XactExamStatus.Draft,
            CreatedAtUtc = now,
            Questions = examQuestions
        };

        db.XactExams.Add(exam);
        await db.SaveChangesAsync(ct);

        var response = new TeacherPaperDetailResponse(
            PaperId: exam.Id,
            Title: exam.Title,
            SubjectId: subject.Id,
            SubjectCode: subject.Code,
            SubjectName: subject.Name,
            Medium: exam.Medium,
            DurationMinutes: exam.DurationMinutes,
            QuestionCount: exam.QuestionCount,
            Status: exam.Status.ToString(),
            AssignmentCount: 0,
            CreatedAtUtc: exam.CreatedAtUtc,
            Questions: responseQuestions);

        return Results.Created($"/api/v1/xact/teacher/papers/{exam.Id}", response);
    }

    // MVP-11-002: GET /api/v1/xact/teacher/papers
    public async Task<IResult> ListPapersAsync(
        ClaimsPrincipal principal,
        Guid? subjectId,
        string? status,
        int? page,
        int? pageSize,
        CancellationToken ct)
    {
        var (teacher, authError) = await ResolveApprovedTeacherAsync(principal, ct);
        if (authError is not null) return authError;

        var p = page ?? 1;
        var size = pageSize ?? 20;
        if (p < 1 || size is < 1 or > 100 || (long)(p - 1) * size > int.MaxValue)
        {
            return Bad("Invalid pagination; page starts at 1 and pageSize must be between 1 and 100.");
        }

        XactExamStatus? statusFilter = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!TryParseNamedEnum<XactExamStatus>(status.Trim(), out var parsed))
            {
                return Bad("Invalid status; allowed values are Draft, Published, or Archived.");
            }
            statusFilter = parsed;
        }

        var query = db.XactExams
            .AsNoTracking()
            .Where(e => e.ExamType == TeacherPaperExamType && e.OwnerTeacherId == teacher!.Id);

        if (subjectId.HasValue && subjectId.Value != Guid.Empty)
        {
            query = query.Where(e => e.SubjectId == subjectId.Value);
        }

        if (statusFilter.HasValue)
        {
            query = query.Where(e => e.Status == statusFilter.Value);
        }

        var totalCount = await query.CountAsync(ct);
        var paged = await query
            .OrderByDescending(e => e.CreatedAtUtc)
            .ThenBy(e => e.Id)
            .Skip((p - 1) * size)
            .Take(size)
            .ToListAsync(ct);

        var subjectIds = paged.Select(e => e.SubjectId).Distinct().ToList();
        var subjects = await db.Subjects
            .AsNoTracking()
            .Where(s => subjectIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, ct);

        var paperIds = paged.Select(e => e.Id).ToList();
        var assignmentCounts = await db.XactAssignments
            .AsNoTracking()
            .Where(a => paperIds.Contains(a.ExamId) && a.TeacherProfileId == teacher!.Id)
            .GroupBy(a => a.ExamId)
            .Select(g => new { ExamId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.ExamId, x => x.Count, ct);

        var items = paged.Select(e =>
        {
            subjects.TryGetValue(e.SubjectId, out var sub);
            assignmentCounts.TryGetValue(e.Id, out var count);
            return new TeacherPaperSummaryResponse(
                PaperId: e.Id,
                Title: e.Title,
                SubjectId: e.SubjectId,
                SubjectCode: sub?.Code ?? string.Empty,
                SubjectName: sub?.Name ?? string.Empty,
                Medium: e.Medium,
                DurationMinutes: e.DurationMinutes,
                QuestionCount: e.QuestionCount,
                Status: e.Status.ToString(),
                AssignmentCount: count,
                CreatedAtUtc: e.CreatedAtUtc);
        }).ToList();

        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)size);
        return Results.Ok(new XactPagedResult<TeacherPaperSummaryResponse>(items, p, size, totalCount, totalPages));
    }

    // MVP-11-003: GET /api/v1/xact/teacher/papers/{paperId}
    public async Task<IResult> GetPaperAsync(
        Guid paperId,
        ClaimsPrincipal principal,
        CancellationToken ct)
    {
        var (teacher, authError) = await ResolveApprovedTeacherAsync(principal, ct);
        if (authError is not null) return authError;

        var exam = await db.XactExams
            .AsNoTracking()
            .Include(e => e.Questions)
            .FirstOrDefaultAsync(e =>
                e.Id == paperId &&
                e.ExamType == TeacherPaperExamType &&
                e.OwnerTeacherId == teacher!.Id, ct);

        if (exam is null)
        {
            return Results.NotFound();
        }

        var subject = await db.Subjects
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == exam.SubjectId, ct);

        var sourceIds = exam.Questions.Select(q => q.ExternalQuestionSourceId).Distinct().ToList();
        var sources = await db.ExternalQuestionSources
            .AsNoTracking()
            .Where(s => sourceIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, ct);

        var assignmentCount = await db.XactAssignments
            .AsNoTracking()
            .CountAsync(a => a.ExamId == exam.Id && a.TeacherProfileId == teacher!.Id, ct);

        var orderedQuestions = exam.Questions
            .OrderBy(q => q.Position)
            .ThenBy(q => q.Id)
            .ToList();

        var questionDtos = new List<TeacherPaperQuestionResponse>(orderedQuestions.Count);
        foreach (var q in orderedQuestions)
        {
            sources.TryGetValue(q.ExternalQuestionSourceId, out var src);
            var (_, stem, options) = await sourceService.TryResolveSafeQuestionPreviewAsync(q.ExternalQuestionId, ct);
            questionDtos.Add(new TeacherPaperQuestionResponse(
                ExamQuestionId: q.Id,
                Position: q.Position,
                ExternalQuestionSourceId: q.ExternalQuestionSourceId,
                ProviderCode: src?.ProviderCode ?? XactSourceService.DefaultProviderCode,
                AllowedCachingPolicy: src?.AllowedCachingPolicy ?? "ReferenceOnly",
                ExternalQuestionId: q.ExternalQuestionId,
                PermittedSnapshotReference: q.PermittedSnapshotReference,
                Stem: stem,
                Options: options));
        }

        return Results.Ok(new TeacherPaperDetailResponse(
            PaperId: exam.Id,
            Title: exam.Title,
            SubjectId: exam.SubjectId,
            SubjectCode: subject?.Code ?? string.Empty,
            SubjectName: subject?.Name ?? string.Empty,
            Medium: exam.Medium,
            DurationMinutes: exam.DurationMinutes,
            QuestionCount: exam.QuestionCount,
            Status: exam.Status.ToString(),
            AssignmentCount: assignmentCount,
            CreatedAtUtc: exam.CreatedAtUtc,
            Questions: questionDtos));
    }

    // MVP-11-004: POST /api/v1/xact/teacher/papers/{paperId}/assign
    public async Task<IResult> AssignPaperAsync(
        Guid paperId,
        ClaimsPrincipal principal,
        AssignTeacherPaperRequest? request,
        CancellationToken ct)
    {
        if (request is null)
        {
            return Bad("Request body is required.");
        }

        var (teacher, authError) = await ResolveApprovedTeacherAsync(principal, ct);
        if (authError is not null) return authError;

        var exam = await db.XactExams
            .AsNoTracking()
            .FirstOrDefaultAsync(e =>
                e.Id == paperId &&
                e.ExamType == TeacherPaperExamType &&
                e.OwnerTeacherId == teacher!.Id, ct);

        if (exam is null)
        {
            return Results.NotFound();
        }

        if (exam.Status != XactExamStatus.Published)
        {
            return Conflict("Only published teacher papers can be assigned.");
        }

        if (exam.QuestionCount <= 0)
        {
            return Conflict("Cannot assign a paper with no questions.");
        }

        var now = clock.GetUtcNow();
        if (request.DueAtUtc.HasValue && request.DueAtUtc.Value <= now)
        {
            return Bad("DueAtUtc must be in the future.");
        }

        var hasBatch = request.BatchId.HasValue && request.BatchId.Value != Guid.Empty;
        var hasExplicitStudents = request.StudentIds is { Count: > 0 };
        if (!hasBatch && !hasExplicitStudents)
        {
            return Bad("Provide either a valid batchId, a non-empty studentIds list, or both.");
        }

        if (hasBatch)
        {
            var batchValid = await db.ClassBatches
                .AsNoTracking()
                .AnyAsync(b =>
                    b.Id == request.BatchId!.Value &&
                    b.Status != BatchStatus.Cancelled &&
                    b.ClassOffering.TeacherProfileId == teacher!.Id &&
                    b.ClassOffering.Status != ClassStatus.Archived, ct);

            if (!batchValid)
            {
                return Results.NotFound();
            }
        }

        // Eligible enrollments: active student account + active enrollment within access window in teacher's active class/batch.
        var eligibleEnrollmentsQuery =
            from e in db.Enrollments.AsNoTracking()
            join b in db.ClassBatches.AsNoTracking() on e.BatchId equals b.Id
            join c in db.ClassOfferings.AsNoTracking() on b.ClassOfferingId equals c.Id
            join sp in db.StudentProfiles.AsNoTracking() on e.StudentId equals sp.Id
            join u in db.Users.AsNoTracking() on sp.UserId equals u.Id
            where c.TeacherProfileId == teacher!.Id
                  && c.Status != ClassStatus.Archived
                  && b.Status != BatchStatus.Cancelled
                  && e.Status == EnrollmentStatus.Active
                  && e.AccessStartsAtUtc <= now
                  && (e.AccessEndsAtUtc == null || e.AccessEndsAtUtc > now)
                  && u.IsActive
                  && u.SuspendedAtUtc == null
            select new { e.StudentId, e.BatchId };

        if (hasBatch)
        {
            var targetBatchId = request.BatchId!.Value;
            eligibleEnrollmentsQuery = eligibleEnrollmentsQuery.Where(x => x.BatchId == targetBatchId);
        }

        List<Guid> targetStudentIds;
        if (hasExplicitStudents)
        {
            var requestedIds = request.StudentIds!;
            if (requestedIds.Count > MaxRecipientsPerAssignment)
            {
                return Bad($"Cannot assign to more than {MaxRecipientsPerAssignment} students in a single request.");
            }

            if (requestedIds.Any(id => id == Guid.Empty))
            {
                return Bad("StudentIds must contain valid non-empty identifiers.");
            }

            var distinctIds = requestedIds.Distinct().ToList();
            if (distinctIds.Count != requestedIds.Count)
            {
                return Bad("Duplicate studentIds are not allowed in the assignment request.");
            }

            var eligibleSet = (await eligibleEnrollmentsQuery
                .Where(x => distinctIds.Contains(x.StudentId))
                .Select(x => x.StudentId)
                .Distinct()
                .ToListAsync(ct)).ToHashSet();

            var ineligibleCount = distinctIds.Count(id => !eligibleSet.Contains(id));
            if (ineligibleCount > 0)
            {
                return Bad($"{ineligibleCount} recipient(s) are not eligible actively enrolled students for your {(hasBatch ? "selected batch" : "classes")}.");
            }

            targetStudentIds = distinctIds;
        }
        else
        {
            targetStudentIds = await eligibleEnrollmentsQuery
                .Select(x => x.StudentId)
                .Distinct()
                .Take(MaxRecipientsPerAssignment + 1)
                .ToListAsync(ct);

            if (targetStudentIds.Count == 0)
            {
                return Bad("The selected batch has no eligible actively enrolled students.");
            }

            if (targetStudentIds.Count > MaxRecipientsPerAssignment)
            {
                return Bad($"Batch exceeds maximum of {MaxRecipientsPerAssignment} recipients per assignment.");
            }
        }

        // Prevent duplicate active uncompleted assignments of the same paper to the same recipients.
        // Reusing a paper after prior assignments are completed/closed/cancelled creates a new assignment
        // without overwriting historical results (BRD 8.3).
        var alreadyActivelyAssigned = await db.XactAssignmentStudents
            .AsNoTracking()
            .Where(s =>
                targetStudentIds.Contains(s.StudentId) &&
                s.CompletedAtUtc == null &&
                s.Assignment.ExamId == exam.Id &&
                s.Assignment.TeacherProfileId == teacher!.Id &&
                s.Assignment.Status == XactAssignmentStatus.Active)
            .Select(s => s.StudentId)
            .Distinct()
            .ToListAsync(ct);

        if (alreadyActivelyAssigned.Count > 0)
        {
            return Conflict($"{alreadyActivelyAssigned.Count} recipient(s) already have an active uncompleted assignment for this paper.");
        }

        var assignmentId = Guid.NewGuid();
        var assignment = new XactAssignment
        {
            Id = assignmentId,
            ExamId = exam.Id,
            TeacherProfileId = teacher!.Id,
            BatchId = hasBatch ? request.BatchId : null,
            AssignedAtUtc = now,
            DueAtUtc = request.DueAtUtc,
            Status = XactAssignmentStatus.Active,
            AssignmentStudents = targetStudentIds.Select(studentId => new XactAssignmentStudent
            {
                Id = Guid.NewGuid(),
                AssignmentId = assignmentId,
                StudentId = studentId,
                AssignedAtUtc = now,
                CompletedAtUtc = null,
                AttemptId = null
            }).ToList()
        };

        db.XactAssignments.Add(assignment);
        await db.SaveChangesAsync(ct);

        var response = new TeacherAssignmentResponse(
            AssignmentId: assignment.Id,
            PaperId: exam.Id,
            PaperTitle: exam.Title,
            BatchId: assignment.BatchId,
            Status: assignment.Status.ToString(),
            AssignedAtUtc: assignment.AssignedAtUtc,
            DueAtUtc: assignment.DueAtUtc,
            RecipientCount: targetStudentIds.Count,
            RecipientStudentIds: targetStudentIds);

        return Results.Created($"/api/v1/xact/teacher/assignments/{assignment.Id}/results", response);
    }

    // MVP-11-005: GET /api/v1/xact/me/assignments
    public async Task<IResult> ListMyAssignmentsAsync(
        ClaimsPrincipal principal,
        string? status,
        bool? completed,
        int? page,
        int? pageSize,
        CancellationToken ct)
    {
        var (student, authError) = await ResolveStudentAsync(principal, ct);
        if (authError is not null) return authError;

        var p = page ?? 1;
        var size = pageSize ?? 20;
        if (p < 1 || size is < 1 or > 100 || (long)(p - 1) * size > int.MaxValue)
        {
            return Bad("Invalid pagination; page starts at 1 and pageSize must be between 1 and 100.");
        }

        XactAssignmentStatus? statusFilter = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!TryParseNamedEnum<XactAssignmentStatus>(status.Trim(), out var parsed))
            {
                return Bad("Invalid status; allowed values are Active, Closed, or Cancelled.");
            }
            statusFilter = parsed;
        }

        var query = db.XactAssignmentStudents
            .AsNoTracking()
            .Include(s => s.Assignment)
            .ThenInclude(a => a.Exam)
            .Where(s => s.StudentId == student!.Id);

        if (statusFilter.HasValue)
        {
            query = query.Where(s => s.Assignment.Status == statusFilter.Value);
        }

        if (completed.HasValue)
        {
            query = completed.Value
                ? query.Where(s => s.CompletedAtUtc != null)
                : query.Where(s => s.CompletedAtUtc == null);
        }

        var totalCount = await query.CountAsync(ct);
        var paged = await query
            .OrderByDescending(s => s.AssignedAtUtc)
            .ThenBy(s => s.Id)
            .Skip((p - 1) * size)
            .Take(size)
            .ToListAsync(ct);

        var subjectIds = paged.Select(s => s.Assignment.Exam.SubjectId).Distinct().ToList();
        var subjects = await db.Subjects
            .AsNoTracking()
            .Where(sub => subjectIds.Contains(sub.Id))
            .ToDictionaryAsync(sub => sub.Id, ct);

        var teacherProfileIds = paged.Select(s => s.Assignment.TeacherProfileId).Distinct().ToList();
        var teacherNames = await (
            from tp in db.TeacherProfiles.AsNoTracking()
            join u in db.Users.AsNoTracking() on tp.UserId equals u.Id
            where teacherProfileIds.Contains(tp.Id)
            select new { tp.Id, u.FullName }
        ).ToDictionaryAsync(x => x.Id, x => x.FullName, ct);

        var examIds = paged.Select(s => s.Assignment.ExamId).Distinct().ToList();
        var studentAttempts = await db.XactAttempts
            .AsNoTracking()
            .Where(att => att.StudentId == student!.Id && examIds.Contains(att.ExamId))
            .ToListAsync(ct);
        var attemptsById = studentAttempts.ToDictionary(a => a.Id);

        var now = clock.GetUtcNow();
        var items = paged.Select(s =>
        {
            var a = s.Assignment;
            var exam = a.Exam;
            subjects.TryGetValue(exam.SubjectId, out var sub);
            teacherNames.TryGetValue(a.TeacherProfileId, out var teacherName);

            var attempt = ResolveAttempt(s, a.ExamId, attemptsById, studentAttempts);
            var isScored = attempt is not null &&
                           (attempt.Status == XactAttemptStatus.Submitted || attempt.Status == XactAttemptStatus.TimedOut);
            var effectiveCompletedAt = s.CompletedAtUtc ?? (isScored ? attempt!.SubmittedAtUtc : null);
            var attemptStatus = attempt is null ? "NotStarted" : attempt.Status.ToString();
            var isPastDue = a.DueAtUtc.HasValue && a.DueAtUtc.Value < now && effectiveCompletedAt is null;

            return new StudentAssignmentResponse(
                AssignmentId: a.Id,
                AssignmentStudentId: s.Id,
                PaperId: exam.Id,
                PaperTitle: exam.Title,
                SubjectId: exam.SubjectId,
                SubjectCode: sub?.Code ?? string.Empty,
                SubjectName: sub?.Name ?? string.Empty,
                Medium: exam.Medium,
                DurationMinutes: exam.DurationMinutes,
                QuestionCount: exam.QuestionCount,
                TeacherProfileId: a.TeacherProfileId,
                TeacherName: teacherName ?? string.Empty,
                BatchId: a.BatchId,
                AssignmentStatus: a.Status.ToString(),
                AssignedAtUtc: s.AssignedAtUtc,
                DueAtUtc: a.DueAtUtc,
                IsPastDue: isPastDue,
                AttemptId: attempt?.Id ?? s.AttemptId,
                AttemptStatus: attemptStatus,
                CompletedAtUtc: effectiveCompletedAt,
                Score: isScored ? attempt!.Score : null);
        }).ToList();

        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)size);
        return Results.Ok(new XactPagedResult<StudentAssignmentResponse>(items, p, size, totalCount, totalPages));
    }

    // MVP-11-006: GET /api/v1/xact/teacher/assignments/{assignmentId}/results
    public async Task<IResult> GetAssignmentResultsAsync(
        Guid assignmentId,
        ClaimsPrincipal principal,
        CancellationToken ct)
    {
        var (teacher, authError) = await ResolveApprovedTeacherAsync(principal, ct);
        if (authError is not null) return authError;

        var assignment = await db.XactAssignments
            .AsNoTracking()
            .Include(a => a.Exam)
            .Include(a => a.AssignmentStudents)
            .FirstOrDefaultAsync(a =>
                a.Id == assignmentId &&
                a.TeacherProfileId == teacher!.Id, ct);

        if (assignment is null)
        {
            return Results.NotFound();
        }

        var subject = await db.Subjects
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == assignment.Exam.SubjectId, ct);

        var assignedStudentIds = assignment.AssignmentStudents
            .Select(s => s.StudentId)
            .Distinct()
            .ToList();

        var studentNames = await (
            from sp in db.StudentProfiles.AsNoTracking()
            join u in db.Users.AsNoTracking() on sp.UserId equals u.Id
            where assignedStudentIds.Contains(sp.Id)
            select new { sp.Id, u.FullName }
        ).ToDictionaryAsync(x => x.Id, x => x.FullName, ct);

        // Read existing attempts/scoring data ONLY for assigned students on this paper; never recompute scores.
        var explicitAttemptIds = assignment.AssignmentStudents
            .Where(s => s.AttemptId.HasValue)
            .Select(s => s.AttemptId!.Value)
            .Distinct()
            .ToList();

        var attempts = await db.XactAttempts
            .AsNoTracking()
            .Where(att =>
                assignedStudentIds.Contains(att.StudentId) &&
                (att.ExamId == assignment.ExamId || explicitAttemptIds.Contains(att.Id)))
            .ToListAsync(ct);
        var attemptsById = attempts.ToDictionary(a => a.Id);

        var studentResults = new List<AssignedStudentResultItem>(assignment.AssignmentStudents.Count);
        var completedCount = 0;
        var inProgressCount = 0;
        var notStartedCount = 0;
        var scores = new List<decimal>();

        foreach (var recipient in assignment.AssignmentStudents)
        {
            studentNames.TryGetValue(recipient.StudentId, out var studentName);
            var attempt = ResolveAttempt(recipient, assignment.ExamId, attemptsById, attempts);

            if (attempt is null)
            {
                notStartedCount++;
                studentResults.Add(new AssignedStudentResultItem(
                    StudentId: recipient.StudentId,
                    StudentName: studentName ?? string.Empty,
                    AssignedAtUtc: recipient.AssignedAtUtc,
                    CompletedAtUtc: recipient.CompletedAtUtc,
                    AttemptId: null,
                    AttemptStatus: "NotStarted",
                    StartedAtUtc: null,
                    SubmittedAtUtc: null,
                    Score: null,
                    CorrectCount: null,
                    IncorrectCount: null,
                    UnansweredCount: null));
                continue;
            }

            var isFinalized = attempt.Status == XactAttemptStatus.Submitted ||
                              attempt.Status == XactAttemptStatus.TimedOut;
            if (isFinalized)
            {
                completedCount++;
                if (attempt.Score.HasValue)
                {
                    scores.Add(attempt.Score.Value);
                }
            }
            else if (attempt.Status == XactAttemptStatus.InProgress)
            {
                inProgressCount++;
            }
            else
            {
                notStartedCount++;
            }

            studentResults.Add(new AssignedStudentResultItem(
                StudentId: recipient.StudentId,
                StudentName: studentName ?? string.Empty,
                AssignedAtUtc: recipient.AssignedAtUtc,
                CompletedAtUtc: recipient.CompletedAtUtc ?? (isFinalized ? attempt.SubmittedAtUtc : null),
                AttemptId: attempt.Id,
                AttemptStatus: attempt.Status.ToString(),
                StartedAtUtc: attempt.StartedAtUtc,
                SubmittedAtUtc: attempt.SubmittedAtUtc,
                Score: isFinalized ? attempt.Score : null,
                CorrectCount: isFinalized ? attempt.CorrectCount : null,
                IncorrectCount: isFinalized ? attempt.IncorrectCount : null,
                UnansweredCount: isFinalized ? attempt.UnansweredCount : null));
        }

        var orderedStudents = studentResults
            .OrderBy(r => r.StudentName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.StudentId)
            .ToList();

        decimal? averageScore = scores.Count > 0
            ? Math.Round(scores.Average(), 2, MidpointRounding.AwayFromZero)
            : null;

        return Results.Ok(new TeacherAssignmentResultsResponse(
            AssignmentId: assignment.Id,
            PaperId: assignment.ExamId,
            PaperTitle: assignment.Exam.Title,
            SubjectId: assignment.Exam.SubjectId,
            SubjectCode: subject?.Code ?? string.Empty,
            SubjectName: subject?.Name ?? string.Empty,
            BatchId: assignment.BatchId,
            Status: assignment.Status.ToString(),
            AssignedAtUtc: assignment.AssignedAtUtc,
            DueAtUtc: assignment.DueAtUtc,
            QuestionCount: assignment.Exam.QuestionCount,
            TotalAssigned: orderedStudents.Count,
            CompletedCount: completedCount,
            InProgressCount: inProgressCount,
            NotStartedCount: notStartedCount,
            AverageScore: averageScore,
            Students: orderedStudents));
    }

    private static XactAttempt? ResolveAttempt(
        XactAssignmentStudent recipient,
        Guid examId,
        Dictionary<Guid, XactAttempt> attemptsById,
        List<XactAttempt> allAttempts)
    {
        if (recipient.AttemptId.HasValue && attemptsById.TryGetValue(recipient.AttemptId.Value, out var linked))
        {
            return linked;
        }

        return allAttempts
            .Where(a => a.ExamId == examId &&
                        a.StudentId == recipient.StudentId &&
                        a.StartedAtUtc >= recipient.AssignedAtUtc)
            .OrderByDescending(a => a.SubmittedAtUtc ?? a.StartedAtUtc)
            .ThenByDescending(a => a.Id)
            .FirstOrDefault();
    }
}
