namespace URGuru.Modules.Profiles.Domain.Entities;

public sealed class TeacherProfile
{
    public Guid TeacherId { get; set; }
    public Guid? UserId { get; set; }
    public string? PublicName { get; set; }
    public string? Bio { get; set; }
    public string? ApprovalStatus { get; set; }
    public string? Headline { get; set; }
    public short? TeachingExperienceYears { get; set; }
    public string? PublicProfilePhotoRef { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
