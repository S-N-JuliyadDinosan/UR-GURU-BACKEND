namespace URGuru.Modules.AuditReporting.Domain.Entities;

public sealed class AuditReason
{
    public Guid AuditId { get; set; }
    public string ProtectedText { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}
