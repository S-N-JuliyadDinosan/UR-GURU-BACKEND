using System;
using System.Collections.Generic;

namespace URGuru.Api.Xact;

public sealed record XactPaperSummary(
    Guid PaperId,
    string PaperCode,
    string Title,
    Guid SubjectId,
    string SubjectCode,
    string SubjectName,
    int Year,
    string Medium,
    int AvailableQuestions,
    string SourceProvider,
    string Attribution,
    string ContentRightsStatus
);

public sealed record XactTopicSummary(
    string TopicId,
    string Name,
    Guid SubjectId,
    string SubjectCode,
    string SubjectName,
    string Medium,
    int AvailableQuestionCount,
    string SourceProvider
);

public sealed record XactQuestionPreviewOption(
    string OptionId,
    string Text
);

public sealed record XactQuestionPreview(
    string QuestionId,
    string TopicId,
    string TopicName,
    string Medium,
    string Stem,
    IReadOnlyList<XactQuestionPreviewOption> Options,
    int OptionCount,
    int? SourcePaperYear,
    string SourceProvider,
    string Attribution,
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
