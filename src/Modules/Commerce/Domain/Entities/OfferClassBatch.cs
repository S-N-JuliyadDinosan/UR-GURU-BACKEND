namespace URGuru.Modules.Commerce.Domain.Entities;

public sealed class OfferClassBatch
{
    public Guid OfferClassBatchId { get; set; }
    public Guid? OfferId { get; set; }
    public Guid? BatchId { get; set; }
    public bool? IsActive { get; set; }
    public DateTime? AddedAt { get; set; }
}
