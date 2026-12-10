namespace URGuru.Modules.QuestionBank.Domain;

public sealed class ExternalQuestionSource
{
    public Guid Id { get; set; }
    public string ProviderCode { get; set; } = "EXAM_MUNNODI";
    public string DisplayName { get; set; } = "Exam Munnodi External Question Provider";
    public bool IsActive { get; set; } = true;
    public string PermissionStatus { get; set; } = "PendingReview";
    public string? PermissionReference { get; set; }
    public DateTimeOffset? PermissionReviewedAtUtc { get; set; }
    public string AllowedCachingPolicy { get; set; } = "ReferenceOnly"; // ReferenceOnly, MetadataOnly, SnapshotAllowed
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<XactPastPaper> PastPapers { get; set; } = new List<XactPastPaper>();
    public ICollection<XactQuestionConcept> Concepts { get; set; } = new List<XactQuestionConcept>();
}

public sealed class XactPastPaper
{
    public Guid Id { get; set; }
    public Guid ExternalQuestionSourceId { get; set; }
    public ExternalQuestionSource Source { get; set; } = null!;
    public string PaperCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public Guid SubjectId { get; set; }
    public int Year { get; set; }
    public string Medium { get; set; } = string.Empty;
    public int ExpectedQuestionCount { get; set; }
    public string RightsStatus { get; set; } = "PendingReview"; // PendingReview, Approved, Withdrawn
    public string? RightsReference { get; set; }
    public string Attribution { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<XactQuestionConcept> Concepts { get; set; } = new List<XactQuestionConcept>();
}

public sealed class XactQuestionConcept
{
    public Guid Id { get; set; }
    public Guid ExternalQuestionSourceId { get; set; }
    public ExternalQuestionSource Source { get; set; } = null!;
    public Guid? PastPaperId { get; set; }
    public XactPastPaper? PastPaper { get; set; }
    public string CanonicalQuestionKey { get; set; } = string.Empty;
    public Guid SubjectId { get; set; }
    public string TopicId { get; set; } = string.Empty;
    public string TopicName { get; set; } = string.Empty;
    public int? SourcePaperYear { get; set; }
    public string? Difficulty { get; set; }
    public string RightsStatus { get; set; } = "PendingReview"; // PendingReview, Approved, Withdrawn
    public string Attribution { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<XactQuestionTranslation> Translations { get; set; } = new List<XactQuestionTranslation>();
}

public sealed class XactQuestionTranslation
{
    public Guid Id { get; set; }
    public Guid QuestionConceptId { get; set; }
    public XactQuestionConcept QuestionConcept { get; set; } = null!;
    public string TranslationKey { get; set; } = string.Empty;
    public int VersionNumber { get; set; } = 1;
    public string Medium { get; set; } = string.Empty; // Tamil, Sinhala, English
    public string Stem { get; set; } = string.Empty;
    public string OptionsJson { get; set; } = "[]";
    public string ApprovalStatus { get; set; } = "Draft"; // Draft, Approved, Withdrawn
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAtUtc { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<XactAnswerKeyVersion> AnswerKeys { get; set; } = new List<XactAnswerKeyVersion>();
}

public sealed class XactAnswerKeyVersion
{
    public Guid Id { get; set; }
    public Guid QuestionTranslationId { get; set; }
    public XactQuestionTranslation QuestionTranslation { get; set; } = null!;
    public string AnswerKeyCode { get; set; } = string.Empty;
    public int VersionNumber { get; set; } = 1;
    public string CorrectOptionId { get; set; } = string.Empty;
    public string? WrittenExplanation { get; set; }
    public string? ExplanationVideoReference { get; set; }
    public string ApprovalStatus { get; set; } = "Draft"; // Draft, Approved, Superseded, Withdrawn
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAtUtc { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}
