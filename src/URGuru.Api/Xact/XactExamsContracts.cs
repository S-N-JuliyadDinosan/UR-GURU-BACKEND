using System;
using System.Collections.Generic;

namespace URGuru.Api.Xact;

public sealed record CreateXactExamRequest(
    string Mode, // "Practice" | "Mock"
    Guid SubjectId,
    string? Medium,
    Guid? PaperId,
    IReadOnlyList<string>? TopicIds,
    string? Difficulty,
    int QuestionCount,
    int DurationMinutes,
    bool IsTimed = true,
    string? Title = null,
    string? ClientRequestId = null
);

public sealed record XactOptionDto(
    string OptionId,
    string Text
);

public sealed record XactExamQuestionDto(
    Guid ExamQuestionId,
    int Position,
    string ExternalQuestionId,
    string TopicId,
    string TopicName,
    string? Difficulty,
    int? SourcePaperYear,
    string SourceAttribution,
    string Stem,
    IReadOnlyList<XactOptionDto> Options
);

public sealed record XactExamSummaryResponse(
    Guid ExamId,
    string ExamType,
    string Title,
    Guid SubjectId,
    string SubjectName,
    string Medium,
    int QuestionCount,
    int DurationMinutes,
    bool IsTimed,
    decimal MarksPerCorrect,
    decimal NegativeMarksPerIncorrect,
    decimal MaxScore,
    string ScoringPolicyVersion,
    string RevealPolicy,
    string Status,
    DateTimeOffset CreatedAtUtc
);

public sealed record XactExamDetailResponse(
    Guid ExamId,
    string ExamType,
    string Title,
    Guid SubjectId,
    string SubjectName,
    string Medium,
    int QuestionCount,
    int DurationMinutes,
    bool IsTimed,
    decimal MarksPerCorrect,
    decimal NegativeMarksPerIncorrect,
    decimal MaxScore,
    string ScoringPolicyVersion,
    string RevealPolicy,
    string Status,
    DateTimeOffset CreatedAtUtc,
    IReadOnlyList<XactExamQuestionDto> Questions
);

public sealed record XactSavedAnswerDto(
    Guid ExamQuestionId,
    string? SelectedOptionId,
    DateTimeOffset SavedAtUtc,
    long ClientSequence
);

public sealed record XactAttemptStateResponse(
    Guid AttemptId,
    Guid ExamId,
    string ExamTitle,
    string ExamType,
    Guid SubjectId,
    string SubjectName,
    string Medium,
    string Status,
    bool Resumed,
    bool IsTimed,
    int DurationMinutes,
    int GracePeriodSeconds,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset DeadlineAtUtc,
    DateTimeOffset ServerNowUtc,
    long RemainingSeconds,
    DateTimeOffset? SubmittedAtUtc,
    IReadOnlyList<XactExamQuestionDto> Questions,
    IReadOnlyList<XactSavedAnswerDto> SavedAnswers
);

public sealed record SaveXactAnswerRequest(
    string? SelectedOptionId,
    long? ClientSequence = null,
    string? IdempotencyKey = null
);

public sealed record XactSaveAnswerResponse(
    Guid AttemptId,
    Guid ExamQuestionId,
    string? SelectedOptionId,
    DateTimeOffset SavedAtUtc,
    long ClientSequence,
    bool IgnoredStaleRetry
);

public sealed record XactTopicBreakdownDto(
    string TopicId,
    string TopicName,
    int TotalQuestions,
    int CorrectCount,
    int IncorrectCount,
    int UnansweredCount,
    decimal? AccuracyPercent,
    bool InsufficientSample
);

public sealed record XactResultQuestionReviewDto(
    Guid ExamQuestionId,
    int Position,
    string TopicId,
    string TopicName,
    int? SourcePaperYear,
    string SourceAttribution,
    string Stem,
    IReadOnlyList<XactOptionDto> Options,
    string? SelectedOptionId,
    string? CorrectOptionId,
    bool? IsCorrect,
    string? WrittenExplanation
);

public sealed record XactAttemptResultResponse(
    Guid AttemptId,
    Guid ExamId,
    string ExamTitle,
    string ExamType,
    Guid SubjectId,
    string SubjectName,
    string Medium,
    string Status,
    decimal? Score,
    decimal MaxScore,
    decimal? AccuracyPercent,
    int TotalQuestions,
    int CorrectCount,
    int IncorrectCount,
    int UnansweredCount,
    long DurationTakenSeconds,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset DeadlineAtUtc,
    DateTimeOffset? SubmittedAtUtc,
    string ScoringPolicyVersion,
    string RevealPolicy,
    bool ExplanationsRevealed,
    IReadOnlyList<XactTopicBreakdownDto> TopicBreakdown,
    IReadOnlyList<XactResultQuestionReviewDto> Questions
);

public sealed record XactAttemptHistoryItemResponse(
    Guid AttemptId,
    Guid ExamId,
    string ExamTitle,
    string ExamType,
    Guid SubjectId,
    string SubjectName,
    string Medium,
    string Status,
    decimal? Score,
    decimal MaxScore,
    int QuestionCount,
    int CorrectCount,
    int IncorrectCount,
    int UnansweredCount,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset DeadlineAtUtc,
    DateTimeOffset? SubmittedAtUtc
);

public sealed record XactPagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages
);

public sealed record XactAvailabilitySubjectDto(
    Guid SubjectId,
    string Code,
    string Name
);

public sealed record XactAvailabilityResponse(
    bool PolicyConfigured,
    string? PolicyBlockedReason,
    string? PolicyVersion,
    IReadOnlyList<int> AllowedQuestionCounts,
    IReadOnlyList<int> AllowedDurationMinutes,
    decimal? MarksPerCorrect,
    decimal? NegativeMarksPerIncorrect,
    int? MaxAttemptsPerExam,
    bool AllowUnlimitedAttempts,
    string? RevealPolicy,
    bool AllowDifficultyFilter,
    string StudentMedium,
    IReadOnlyList<XactAvailabilitySubjectDto> EligibleSubjects,
    IReadOnlyList<XactPaperSummary> ApprovedPapers,
    IReadOnlyList<XactTopicSummary> ApprovedTopics
);
