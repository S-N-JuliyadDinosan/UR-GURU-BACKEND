namespace URGuru.Modules.Catalog.Domain.Entities;

public sealed class CatalogTranslation
{
    public Guid CatalogTranslationId { get; set; }
    public string? EntityType { get; set; }
    public Guid? EntityId { get; set; }
    public string? MediumCode { get; set; }
    public string? DisplayName { get; set; }
    public int? VersionNo { get; set; }
    public string? ApprovalStatus { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
