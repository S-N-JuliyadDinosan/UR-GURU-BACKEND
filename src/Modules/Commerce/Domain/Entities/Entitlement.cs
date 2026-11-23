namespace URGuru.Modules.Commerce.Domain.Entities;

public sealed class Entitlement
{
    public Guid EntitlementId { get; set; }
    public Guid? OrderItemId { get; set; }
    public Guid? StudentId { get; set; }
    public string? ScopeType { get; set; }
    public DateTime? ValidFrom { get; set; }
    public DateTime? ValidUntil { get; set; }
    public string? Status { get; set; }
    public Guid? ScopeId { get; set; }
    public string? AccessPolicyVersion { get; set; }
    public DateTime? RevokedAt { get; set; }
    public DateTime? GrantedAt { get; set; }
    public string? RevocationReasonCode { get; set; }
}
