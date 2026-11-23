namespace URGuru.Modules.Profiles.Domain.Entities;

public sealed class VerificationEvidence
{
    public Guid EvidenceId { get; set; }
    public Guid? TeacherVerificationId { get; set; }
    public Guid? IdentityCheckId { get; set; }
    public Guid UploadId { get; set; }
    public string EvidenceType { get; set; } = string.Empty;
    public DateTime UploadedAt { get; set; }
}
