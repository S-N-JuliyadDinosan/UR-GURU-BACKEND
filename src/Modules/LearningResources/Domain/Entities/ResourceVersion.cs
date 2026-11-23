namespace URGuru.Modules.LearningResources.Domain.Entities;

public sealed class ResourceVersion
{
    public Guid ResourceVersionId { get; set; }
    public Guid? ResourceId { get; set; }
    public Guid? MediaAssetId { get; set; }
    public int? VersionNo { get; set; }
    public string? Status { get; set; }
    public string? OriginalFilename { get; set; }
    public string? ChecksumSha256 { get; set; }
    public DateTime? UploadedAt { get; set; }
    public DateTime? PublishedAt { get; set; }
    public DateTime? ArchivedAt { get; set; }
}
