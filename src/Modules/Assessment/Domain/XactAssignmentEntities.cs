namespace URGuru.Modules.Assessment.Domain;

public enum XactAssignmentStatus
{
    Active = 0,
    Closed = 1,
    Cancelled = 2
}

public sealed class XactAssignment
{
    public Guid Id { get; set; }
    public Guid ExamId { get; set; }
    public XactExam Exam { get; set; } = null!;
    public Guid TeacherProfileId { get; set; }
    public Guid? BatchId { get; set; }
    public DateTimeOffset AssignedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? DueAtUtc { get; set; }
    public XactAssignmentStatus Status { get; set; } = XactAssignmentStatus.Active;

    public ICollection<XactAssignmentStudent> AssignmentStudents { get; set; } = new List<XactAssignmentStudent>();
}

public sealed class XactAssignmentStudent
{
    public Guid Id { get; set; }
    public Guid AssignmentId { get; set; }
    public XactAssignment Assignment { get; set; } = null!;
    public Guid StudentId { get; set; }
    public DateTimeOffset AssignedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAtUtc { get; set; }
    public Guid? AttemptId { get; set; }
}
