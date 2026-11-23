namespace URGuru.Modules.LearningResources.Domain.Entities;

public sealed class LearningResource
{
    public Guid ResourceId { get; set; }
    public Guid? ClassId { get; set; }
    public Guid? OwnerTeacherId { get; set; }
    public string? Title { get; set; }
    public string? Visibility { get; set; }
    public string? Status { get; set; }
    public string? Description { get; set; }
    public string? MediumCode { get; set; }
    public Guid? SubjectId { get; set; }
    public DateTime? PublishedAt { get; set; }
    public DateTime? CreatedAt { get; set; }
}
