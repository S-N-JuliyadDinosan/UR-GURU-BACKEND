namespace URGuru.Modules.Assessment.Domain.Entities;

public sealed class Assignment
{
    public Guid AssignmentId { get; set; }
    public Guid? PaperVersionId { get; set; }
    public Guid? TeacherId { get; set; }
    public Guid? BatchId { get; set; }
    public DateTime? OpensAt { get; set; }
    public DateTime? DueAt { get; set; }
    public int? AttemptLimit { get; set; }
    public string? Title { get; set; }
    public string? InstructionsRef { get; set; }
    public int? TimeLimitMinutes { get; set; }
    public bool? AllowLate { get; set; }
    public string? Status { get; set; }
    public DateTime? CreatedAt { get; set; }
}
