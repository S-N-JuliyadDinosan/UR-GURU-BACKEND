namespace URGuru.Modules.LearningResources.Domain;

public enum LearningMaterialStatus
{
    Active = 0,
    Archived = 1,
    Withdrawn = 2
}

public sealed class LearningMaterial
{
    public Guid Id { get; set; }
    public Guid ClassOfferingId { get; set; }
    public Guid? BatchId { get; set; }
    public Guid UploadedByTeacherId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string OriginalFileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = "application/pdf";
    public long FileSizeBytes { get; set; }
    public string SecureStorageKey { get; set; } = string.Empty;
    public LearningMaterialStatus Status { get; set; } = LearningMaterialStatus.Active;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? WithdrawnAtUtc { get; set; }
}
