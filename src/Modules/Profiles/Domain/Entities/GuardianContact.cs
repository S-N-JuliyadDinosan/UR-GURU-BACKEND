namespace URGuru.Modules.Profiles.Domain.Entities;

public sealed class GuardianContact
{
    public Guid GuardianId { get; set; }
    public Guid? StudentId { get; set; }
    public string? ContactMethod { get; set; }
    public string? ContactValueEncrypted { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public string? RelationshipCode { get; set; }
    public string? FullNameEncrypted { get; set; }
    public string? ConsentContactStatus { get; set; }
    public DateTime? CreatedAt { get; set; }
}
