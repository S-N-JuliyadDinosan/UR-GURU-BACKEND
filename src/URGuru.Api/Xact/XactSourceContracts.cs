using System;
using System.Collections.Generic;

namespace URGuru.Api.Xact;

public sealed record XactPaperSummary(
    string PaperId,
    string Title,
    string SubjectCode,
    string SubjectName,
    int Year,
    string Medium,
    int TotalQuestions,
    string SourceProvider,
    string Attribution,
    string ContentRightsStatus
);

public sealed record XactTopicSummary(
    string TopicId,
    string Name,
    string SubjectCode,
    string SubjectName,
    int? UnitNumber,
    int AvailableQuestionCount,
    string SourceProvider
);

public sealed record XactQuestionPreview(
    string QuestionId,
    string TopicId,
    string TopicName,
    string Stem,
    IReadOnlyList<string> Options,
    int OptionCount,
    string SourcePaperYear,
    string SourceProvider,
    bool HasExplanationAvailable
);

public sealed record XactSourceHealth(
    string ProviderCode,
    string DisplayName,
    bool IsActive,
    string PermissionStatus,
    string? PermissionReference,
    string AllowedCachingPolicy,
    bool IsExternalServiceReachable,
    string ServiceStatus,
    string Message,
    DateTimeOffset CheckedAtUtc
);
