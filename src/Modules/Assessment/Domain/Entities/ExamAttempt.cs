namespace URGuru.Modules.Assessment.Domain.Entities;

public sealed class ExamAttempt
{
    public Guid AttemptId { get; set; }
    public Guid? StudentId { get; set; }
    public Guid? MockExamId { get; set; }
    public Guid? AssignmentRecipientId { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public string? Status { get; set; }
    public DateTime? LastAutosaveAt { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public int? TimeSpentSeconds { get; set; }
    public string? SubmittedReasonCode { get; set; }
    public int? AttemptNumber { get; set; }
    public int? GradingVersion { get; set; }
}
