namespace URGuru.Modules.Commerce.Domain.Entities;

public sealed class Offer
{
    public Guid OfferId { get; set; }
    public string? OfferType { get; set; }
    public string? Name { get; set; }
    public decimal? Amount { get; set; }
    public string? Currency { get; set; }
    public string? Status { get; set; }
    public DateTime? StartsAt { get; set; }
    public DateTime? EndsAt { get; set; }
    public bool? TaxInclusive { get; set; }
    public int? VersionNo { get; set; }
}
