using System;
using System.Collections.Generic;

namespace URGuru.Api.Xact;

public sealed record XactPagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages
);

// MVP-11-001: Create teacher MCQ paper
public sealed record CreateTeacherPaperQuestionItem(
    string ExternalQuestionId,
    string? ProviderCode = null,
    string? PermittedSnapshotReference = null
);

public sealed record CreateTeacherPaperRequest(
    string Title,
    Guid SubjectId,
    string Medium,
    int DurationMinutes,
    IReadOnlyList<CreateTeacherPaperQuestionItem> Questions,
    bool Publish = true
);

// MVP-11-002: List my teacher papers
public sealed record TeacherPaperSummaryResponse(
    Guid PaperId,
    string Title,
    Guid SubjectId,
    string SubjectCode,
    string SubjectName,
    string Medium,
    int DurationMinutes,
    int QuestionCount,
    string Status,
    int AssignmentCount,
    DateTimeOffset CreatedAtUtc
);

// MVP-11-003: View teacher paper (never exposes correct answers or explanations)
public sealed record TeacherPaperQuestionResponse(
    Guid ExamQuestionId,
    int Position,
    Guid ExternalQuestionSourceId,
    string ProviderCode,
    string AllowedCachingPolicy,
    string ExternalQuestionId,
    string? PermittedSnapshotReference,
    string? Stem,
    IReadOnlyList<string>? Options
);

public sealed record TeacherPaperDetailResponse(
    Guid PaperId,
    string Title,
    Guid SubjectId,
    string SubjectCode,
    string SubjectName,
    string Medium,
    int DurationMinutes,
    int QuestionCount,
    string Status,
    int AssignmentCount,
    DateTimeOffset CreatedAtUtc,
    IReadOnlyList<TeacherPaperQuestionResponse> Questions
);

// MVP-11-004: Assign paper to eligible enrolled students
public sealed record AssignTeacherPaperRequest(
    Guid? BatchId,
    IReadOnlyList<Guid>? StudentIds,
    DateTimeOffset? DueAtUtc
);

public sealed record TeacherAssignmentResponse(
    Guid AssignmentId,
    Guid PaperId,
    string PaperTitle,
    Guid? BatchId,
    string Status,
    DateTimeOffset AssignedAtUtc,
    DateTimeOffset? DueAtUtc,
    int RecipientCount,
    IReadOnlyList<Guid> RecipientStudentIds
);

// MVP-11-005: List assigned papers (Student) — never exposes answer keys or explanations
public sealed record StudentAssignmentResponse(
    Guid AssignmentId,
    Guid AssignmentStudentId,
    Guid PaperId,
    string PaperTitle,
    Guid SubjectId,
    string SubjectCode,
    string SubjectName,
    string Medium,
    int DurationMinutes,
    int QuestionCount,
    Guid TeacherProfileId,
    string TeacherName,
    Guid? BatchId,
    string AssignmentStatus,
    DateTimeOffset AssignedAtUtc,
    DateTimeOffset? DueAtUtc,
    bool IsPastDue,
    Guid? AttemptId,
    string AttemptStatus,
    DateTimeOffset? CompletedAtUtc,
    decimal? Score
);

// MVP-11-006: Get students assignment results (Teacher)
public sealed record AssignedStudentResultItem(
    Guid StudentId,
    string StudentName,
    DateTimeOffset AssignedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    Guid? AttemptId,
    string AttemptStatus,
    DateTimeOffset? StartedAtUtc,
    DateTimeOffset? SubmittedAtUtc,
    decimal? Score,
    int? CorrectCount,
    int? IncorrectCount,
    int? UnansweredCount
);

public sealed record TeacherAssignmentResultsResponse(
    Guid AssignmentId,
    Guid PaperId,
    string PaperTitle,
    Guid SubjectId,
    string SubjectCode,
    string SubjectName,
    Guid? BatchId,
    string Status,
    DateTimeOffset AssignedAtUtc,
    DateTimeOffset? DueAtUtc,
    int QuestionCount,
    int TotalAssigned,
    int CompletedCount,
    int InProgressCount,
    int NotStartedCount,
    decimal? AverageScore,
    IReadOnlyList<AssignedStudentResultItem> Students
);
