namespace URGuru.Modules.Commerce.Domain.Entities;

public sealed class OrderHeader
{
    public Guid OrderId { get; set; }
    public Guid? StudentId { get; set; }
    public string? Reference { get; set; }
    public decimal? TotalAmount { get; set; }
    public string? Currency { get; set; }
    public string? Status { get; set; }
    public decimal? SubtotalAmount { get; set; }
    public decimal? DiscountAmount { get; set; }
    public decimal? TaxAmount { get; set; }
    public string? IdempotencyKey { get; set; }
    public DateTime? CreatedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public string? CustomerSnapshotRef { get; set; }
}
