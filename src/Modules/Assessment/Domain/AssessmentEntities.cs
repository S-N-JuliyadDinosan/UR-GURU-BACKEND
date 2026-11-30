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
    Cancelled = 3
}

public sealed class XactExam
{
    public Guid Id { get; set; }
    public string ExamType { get; set; } = "Practice"; // Practice, Mock, TeacherPaper
    public Guid SubjectId { get; set; }
    public string Medium { get; set; } = "Tamil";
    public Guid? OwnerTeacherId { get; set; }
    /// <summary>Student who generated a Practice/Mock exam. Null for teacher papers.</summary>
    public Guid? OwnerStudentId { get; set; }
    public string Title { get; set; } = string.Empty;
    public int DurationMinutes { get; set; } = 60;
    public int QuestionCount { get; set; }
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
    public string ExternalQuestionId { get; set; } = string.Empty; // External string ID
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
    public int CorrectCount { get; set; }
    public int IncorrectCount { get; set; }
    public int UnansweredCount { get; set; }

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
    public bool? IsCorrect { get; set; }
}
