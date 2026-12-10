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

public enum CatalogResourceCategory
{
    ResourceBook = 0,
    SubjectNote = 1,
    ShortNote = 2
}

public enum CatalogResourceStatus
{
    Draft = 0,
    Published = 1,
    Unpublished = 2,
    Archived = 3
}

public enum CatalogResourceSourceType
{
    ExternalUrl = 0,
    UploadedPdf = 1
}

public sealed class CatalogResource
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public CatalogResourceCategory Category { get; set; } = CatalogResourceCategory.ResourceBook;
    public Guid SubjectId { get; set; }
    public string Medium { get; set; } = string.Empty;
    public string PublisherOrSource { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? UnitRange { get; set; }
    public string? SyllabusEdition { get; set; }
    public CatalogResourceSourceType SourceType { get; set; } = CatalogResourceSourceType.ExternalUrl;
    public string? ExternalUrl { get; set; }
    public string? SecureStorageKey { get; set; }
    public string? OriginalFileName { get; set; }
    public string? ContentType { get; set; }
    public long? FileSizeBytes { get; set; }
    public string? RedistributionBasis { get; set; }
    public int Version { get; set; } = 1;
    public CatalogResourceStatus Status { get; set; } = CatalogResourceStatus.Draft;
    public Guid CreatedByAdminId { get; set; }
    public Guid? UpdatedByAdminId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? PublishedAtUtc { get; set; }
}
