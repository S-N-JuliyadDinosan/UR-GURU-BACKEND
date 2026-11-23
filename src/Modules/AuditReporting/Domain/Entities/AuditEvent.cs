namespace URGuru.Modules.AuditReporting.Domain.Entities;

public sealed class AuditEvent
{
    public Guid AuditId { get; set; }
    public Guid? ActorUserId { get; set; }
    public string? Action { get; set; }
    public string? EntityType { get; set; }
    public Guid? EntityId { get; set; }
    public DateTime? OccurredAt { get; set; }
    public string? RestrictedMetaRef { get; set; }
    public string? CorrelationId { get; set; }
    public string? IpAddressHash { get; set; }
    public string? EventHash { get; set; }
    public string? OutcomeCode { get; set; }
    public string? SourceModule { get; set; }
}
