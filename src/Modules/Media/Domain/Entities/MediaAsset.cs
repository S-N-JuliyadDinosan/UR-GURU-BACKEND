namespace URGuru.Modules.Media.Domain.Entities;

public sealed class MediaAsset
{
    public Guid MediaAssetId { get; set; }
    public Guid? OwnerUserId { get; set; }
    public string? StorageKey { get; set; }
    public string? ContentType { get; set; }
    public string? ProcessingStatus { get; set; }
    public string? Visibility { get; set; }
    public long? ByteSize { get; set; }
    public string? ChecksumSha256 { get; set; }
    public string? OriginalFilename { get; set; }
    public int? DurationSeconds { get; set; }
    public DateTime? CreatedAt { get; set; }
    public DateTime? PublishedAt { get; set; }
    public string? TranscodeJobRef { get; set; }
}
