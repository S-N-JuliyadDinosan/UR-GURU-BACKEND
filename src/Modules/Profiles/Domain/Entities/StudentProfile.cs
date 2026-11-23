namespace URGuru.Modules.Profiles.Domain.Entities;

public sealed class StudentProfile
{
    public Guid StudentId { get; set; }
    public Guid? UserId { get; set; }
    public short? Grade { get; set; }
    public Guid? StreamId { get; set; }
    public string? MediumCode { get; set; }
    public DateOnly? BirthDate { get; set; }
    public short? ExpectedExamYear { get; set; }
    public string? ProfileStatus { get; set; }
    public DateTime? RegisteredAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
