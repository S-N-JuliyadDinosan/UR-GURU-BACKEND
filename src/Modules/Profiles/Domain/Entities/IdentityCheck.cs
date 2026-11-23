namespace URGuru.Modules.Profiles.Domain.Entities;

public sealed class IdentityCheck
{
    public Guid IdentityCheckId { get; set; }
    public Guid? UserId { get; set; }
    public string? CheckType { get; set; }
    public string? Status { get; set; }
    public string? ProviderRef { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public DateTime? RequestedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? VerificationMethod { get; set; }
    public string? FailureReasonCode { get; set; }
    public string? RestrictedEvidenceRef { get; set; }
}
