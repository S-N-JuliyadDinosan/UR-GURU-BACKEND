namespace URGuru.Modules.Classes.Domain.Entities;

public sealed class DemoVideo
{
    public Guid DemoVideoId { get; set; }
    public Guid? ClassId { get; set; }
    public Guid? MediaAssetId { get; set; }
    public Guid? ReviewerUserId { get; set; }
    public string? Title { get; set; }
    public string? MediumCode { get; set; }
    public string? ReviewStatus { get; set; }
    public int? DurationSeconds { get; set; }
    public DateTime? CreatedAt { get; set; }
    public DateTime? PublishedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
