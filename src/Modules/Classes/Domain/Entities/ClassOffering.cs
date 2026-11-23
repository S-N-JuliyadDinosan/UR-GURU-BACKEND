namespace URGuru.Modules.Classes.Domain.Entities;

public sealed class ClassOffering
{
    public Guid ClassId { get; set; }
    public Guid? TeacherId { get; set; }
    public Guid? SubjectId { get; set; }
    public Guid? SyllabusId { get; set; }
    public string? MediumCode { get; set; }
    public string? Title { get; set; }
    public string? Status { get; set; }
    public string? DescriptionRef { get; set; }
    public bool? TrialAvailable { get; set; }
    public DateTime? PublishedAt { get; set; }
    public DateTime? CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
