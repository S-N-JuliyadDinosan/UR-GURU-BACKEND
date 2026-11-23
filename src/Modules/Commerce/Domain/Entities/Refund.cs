namespace URGuru.Modules.Commerce.Domain.Entities;

public sealed class Refund
{
    public Guid RefundId { get; set; }
    public Guid? OrderItemId { get; set; }
    public Guid? PaymentAttemptId { get; set; }
    public decimal? Amount { get; set; }
    public string? Status { get; set; }
    public Guid? ApprovedByUserId { get; set; }
    public string? ReasonCode { get; set; }
    public Guid? RequestedByUserId { get; set; }
    public DateTime? RequestedAt { get; set; }
    public DateTime? DecisionAt { get; set; }
    public string? ProviderRefundRef { get; set; }
    public DateTime? ProcessedAt { get; set; }
    public string? DecisionReasonRef { get; set; }
}
