namespace URGuru.Modules.Profiles.Domain.Entities;

public sealed class TeacherVerification
{
    public Guid VerificationId { get; set; }
    public Guid? TeacherId { get; set; }
    public Guid? ReviewerUserId { get; set; }
    public string? Status { get; set; }
    public string? EvidenceRef { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public string? EvidenceType { get; set; }
    public string? DecisionReasonRef { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public DateTime? CreatedAt { get; set; }
}
