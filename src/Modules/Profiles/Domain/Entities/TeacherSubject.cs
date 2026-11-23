namespace URGuru.Modules.Profiles.Domain.Entities;

public sealed class TeacherSubject
{
    public Guid TeacherSubjectId { get; set; }
    public Guid? TeacherId { get; set; }
    public Guid? SubjectId { get; set; }
    public string? MediumCode { get; set; }
    public string? ApprovalStatus { get; set; }
    public string? QualificationEvidenceRef { get; set; }
    public DateTime? VerifiedAt { get; set; }
}
