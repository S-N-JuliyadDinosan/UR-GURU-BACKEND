namespace URGuru.Modules.Assessment.Domain.Entities;

public sealed class AssignmentRecipient
{
    public Guid AssignmentRecipientId { get; set; }
    public Guid? AssignmentId { get; set; }
    public Guid? StudentId { get; set; }
    public string? AccessStatus { get; set; }
    public DateTime? AssignedAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? LastNotifiedAt { get; set; }
    public string? StatusReasonCode { get; set; }
}
