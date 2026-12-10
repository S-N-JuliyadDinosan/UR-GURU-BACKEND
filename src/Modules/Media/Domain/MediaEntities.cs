namespace URGuru.Modules.Media.Domain;

public enum DemoVideoProcessingStatus
{
    Uploading = 0,
    Processing = 1,
    Ready = 2,
    Failed = 3
}

public enum DemoVideoModerationStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
    Withdrawn = 3
}

public sealed class DemoVideo
{
    public Guid Id { get; set; }
    public Guid TeacherProfileId { get; set; }
    public Guid ClassOfferingId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string SecureStorageKey { get; set; } = string.Empty;
    public string? ProviderAssetId { get; set; }
    public string ContentType { get; set; } = "video/mp4";
    public long FileSizeBytes { get; set; }
    public int DurationSeconds { get; set; }
    public DemoVideoProcessingStatus ProcessingStatus { get; set; } = DemoVideoProcessingStatus.Uploading;
    public DemoVideoModerationStatus ModerationStatus { get; set; } = DemoVideoModerationStatus.Pending;
    public Guid? ReviewedByAdminId { get; set; }
    public DateTimeOffset? ReviewedAtUtc { get; set; }
    public string? RejectionReason { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? PublishedAtUtc { get; set; }
    public bool RightsDeclared { get; set; }
    public string? RightsEvidence { get; set; }
    public DateTimeOffset? UploadExpiresAtUtc { get; set; }
    public DateTimeOffset? UploadedAtUtc { get; set; }
}
