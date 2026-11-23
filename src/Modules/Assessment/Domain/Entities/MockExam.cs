namespace URGuru.Modules.Assessment.Domain.Entities;

public sealed class MockExam
{
    public Guid MockExamId { get; set; }
    public Guid? StudentId { get; set; }
    public Guid? PresetId { get; set; }
    public Guid? SubjectId { get; set; }
    public Guid? PaperSourceId { get; set; }
    public string? ExamMode { get; set; }
    public string? MediumCode { get; set; }
    public string? Status { get; set; }
    public DateTime? CreatedAt { get; set; }
    public string? DifficultyMixJson { get; set; }
    public int? TimeLimitSeconds { get; set; }
    public int? AttemptLimit { get; set; }
    public DateTime? GeneratedAt { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public string? ScoringPolicyVersion { get; set; }
    public int? ItemCount { get; set; }
}
