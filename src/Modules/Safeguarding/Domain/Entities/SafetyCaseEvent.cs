namespace URGuru.Modules.Safeguarding.Domain.Entities;

public sealed class SafetyCaseEvent
{
    public Guid CaseEventId { get; set; }
    public Guid? ReportId { get; set; }
    public Guid? ActorUserId { get; set; }
    public string? ActionCode { get; set; }
    public DateTime? OccurredAt { get; set; }
    public string? RestrictedNoteRef { get; set; }
    public string? PreviousStatus { get; set; }
    public string? NewStatus { get; set; }
    public string? ActionReasonCode { get; set; }
    public string? RestrictedEvidenceRef { get; set; }
}
