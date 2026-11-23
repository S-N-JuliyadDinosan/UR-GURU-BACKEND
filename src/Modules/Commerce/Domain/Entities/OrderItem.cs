namespace URGuru.Modules.Commerce.Domain.Entities;

public sealed class OrderItem
{
    public Guid OrderItemId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? OfferId { get; set; }
    public decimal? Amount { get; set; }
    public string? Currency { get; set; }
    public string? Status { get; set; }
    public string? ItemType { get; set; }
    public int? Quantity { get; set; }
    public decimal? UnitPrice { get; set; }
    public decimal? TaxAmount { get; set; }
    public decimal? RefundedAmount { get; set; }
    public string? DescriptionSnapshot { get; set; }
}
