namespace URGuru.Modules.Assessment.Domain.Entities;

public sealed class AttemptAnswer
{
    public Guid AttemptAnswerId { get; set; }
    public Guid? AttemptId { get; set; }
    public Guid? ExamItemId { get; set; }
    public Guid? TeacherPaperItemId { get; set; }
    public Guid? CanonicalOptionId { get; set; }
    public DateTime? SavedAt { get; set; }
    public string? ResponseState { get; set; }
    public int? SaveSequence { get; set; }
    public bool? IsFlagged { get; set; }
    public string? OptionSnapshotRef { get; set; }
}
