namespace URGuru.Modules.Safeguarding.Domain.Entities;

public sealed class SafetyReport
{
    public Guid ReportId { get; set; }
    public Guid? ReporterUserId { get; set; }
    public Guid? SubjectUserId { get; set; }
    public string? Category { get; set; }
    public string? Status { get; set; }
    public string? RestrictedEvidenceRef { get; set; }
    public Guid? AssignedToUserId { get; set; }
    public string? RestrictedDescriptionRef { get; set; }
    public string? PriorityCode { get; set; }
    public DateTime? CreatedAt { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public string? OutcomeCode { get; set; }
}
