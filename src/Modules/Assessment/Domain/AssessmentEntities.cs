namespace URGuru.Modules.Assessment.Domain;

public enum XactExamStatus
{
    Draft = 0,
    Published = 1,
    Archived = 2
}

public enum XactAttemptStatus
{
    InProgress = 0,
    Submitted = 1,
    TimedOut = 2,
    Cancelled = 3,
    AutoSubmitted = 4
}

public sealed class XactExam
{
    public Guid Id { get; set; }
    public string ExamType { get; set; } = "Practice"; // Practice, Mock, TeacherPaper
    public Guid SubjectId { get; set; }
    public string Medium { get; set; } = "Tamil";
    public Guid? OwnerTeacherId { get; set; }
    public Guid? OwnerStudentId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? SourcePaperId { get; set; }
    public int? SourcePaperYear { get; set; }
    public bool IsTimed { get; set; } = true;
    public int DurationMinutes { get; set; } = 60;
    public int QuestionCount { get; set; }
    public string ScoringPolicyVersion { get; set; } = string.Empty;
    public decimal MarksPerCorrect { get; set; } = 1m;
    public decimal NegativeMarksPerIncorrect { get; set; }
    public decimal MaxScore { get; set; }
    public string RevealPolicy { get; set; } = "ScoreOnlyAfterSubmit";
    public int GracePeriodSeconds { get; set; }
    public bool AllowDifficultyFilter { get; set; }
    public string? RequestedDifficulty { get; set; }
    public string? ClientRequestId { get; set; }
    public XactExamStatus Status { get; set; } = XactExamStatus.Draft;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<XactExamQuestion> Questions { get; set; } = new List<XactExamQuestion>();
    public ICollection<XactAttempt> Attempts { get; set; } = new List<XactAttempt>();
}

public sealed class XactExamQuestion
{
    public Guid Id { get; set; }
    public Guid ExamId { get; set; }
    public XactExam Exam { get; set; } = null!;
    public Guid ExternalQuestionSourceId { get; set; }
    public string ExternalQuestionId { get; set; } = string.Empty; // Canonical question key
    public string TranslationId { get; set; } = string.Empty;
    public int TranslationVersion { get; set; } = 1;
    public string AnswerKeyVersionId { get; set; } = string.Empty;
    public int AnswerKeyVersion { get; set; } = 1;
    public string TopicId { get; set; } = string.Empty;
    public string TopicName { get; set; } = string.Empty;
    public string? Difficulty { get; set; }
    public int? SourcePaperYear { get; set; }
    public string SourceAttribution { get; set; } = string.Empty;
    public string StemSnapshot { get; set; } = string.Empty;
    public string OptionsJsonSnapshot { get; set; } = "[]";
    public string CorrectOptionIdSnapshot { get; set; } = string.Empty;
    public string? WrittenExplanationSnapshot { get; set; }
    public int Position { get; set; }
    public string? PermittedSnapshotReference { get; set; }
}

public sealed class XactAttempt
{
    public Guid Id { get; set; }
    public Guid ExamId { get; set; }
    public XactExam Exam { get; set; } = null!;
    public Guid StudentId { get; set; }
    public DateTimeOffset StartedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset DeadlineAtUtc { get; set; }
    public DateTimeOffset? SubmittedAtUtc { get; set; }
    public XactAttemptStatus Status { get; set; } = XactAttemptStatus.InProgress;
    public decimal? Score { get; set; }
    public decimal MaxScore { get; set; }
    public string PolicyVersionSnapshot { get; set; } = string.Empty;
    public string? ScoringSummaryJson { get; set; }
    public int CorrectCount { get; set; }
    public int IncorrectCount { get; set; }
    public int UnansweredCount { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public ICollection<XactAttemptAnswer> Answers { get; set; } = new List<XactAttemptAnswer>();
}

public sealed class XactAttemptAnswer
{
    public Guid Id { get; set; }
    public Guid AttemptId { get; set; }
    public XactAttempt Attempt { get; set; } = null!;
    public Guid ExamQuestionId { get; set; }
    public XactExamQuestion ExamQuestion { get; set; } = null!;
    public string? SelectedOption { get; set; }
    public DateTimeOffset SavedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public long LastClientSequence { get; set; }
    public string? LastIdempotencyKey { get; set; }
    public bool? IsCorrect { get; set; }
}
