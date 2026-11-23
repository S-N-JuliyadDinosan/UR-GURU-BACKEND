namespace URGuru.Modules.Commerce.Domain.Entities;

public sealed class XactPackage
{
    public Guid PackageId { get; set; }
    public string? Code { get; set; }
    public int? AccessDays { get; set; }
    public int? MockAllowance { get; set; }
    public string? Status { get; set; }
    public string? DisplayName { get; set; }
    public string? Description { get; set; }
    public string? FeatureFlagsJson { get; set; }
    public DateTime? CreatedAt { get; set; }
}
