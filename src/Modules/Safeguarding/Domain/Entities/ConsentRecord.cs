namespace URGuru.Modules.Safeguarding.Domain.Entities;

public sealed class ConsentRecord
{
    public Guid ConsentId { get; set; }
    public Guid? UserId { get; set; }
    public Guid? GuardianId { get; set; }
    public string? PolicyVersion { get; set; }
    public string? PurposeCode { get; set; }
    public string? EvidenceRef { get; set; }
    public DateTime? GrantedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? LegalBasisCode { get; set; }
    public string? ConsentStatus { get; set; }
    public string? CapturedByMethod { get; set; }
    public Guid? VerifiedByUserId { get; set; }
    public DateTime? CreatedAt { get; set; }
}
