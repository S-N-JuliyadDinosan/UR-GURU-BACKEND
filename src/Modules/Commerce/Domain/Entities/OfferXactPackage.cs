namespace URGuru.Modules.Commerce.Domain.Entities;

public sealed class OfferXactPackage
{
    public Guid OfferXactPackageId { get; set; }
    public Guid? OfferId { get; set; }
    public Guid? PackageId { get; set; }
    public bool? IsActive { get; set; }
    public DateTime? AddedAt { get; set; }
}
