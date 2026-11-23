namespace URGuru.Modules.Assessment.Domain.Entities;

public sealed class TeacherPaperVersion
{
    public Guid PaperVersionId { get; set; }
    public Guid? TeacherPaperId { get; set; }
    public int? VersionNo { get; set; }
    public string? Status { get; set; }
    public DateTime? PublishedAt { get; set; }
    public int? TotalQuestions { get; set; }
    public int? DurationMinutes { get; set; }
    public string? ScoringPolicyVersion { get; set; }
    public Guid? PublishedByUserId { get; set; }
    public DateTime? CreatedAt { get; set; }
}
