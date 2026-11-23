namespace URGuru.Modules.Payouts.Domain.Entities;

public sealed class PayoutBatch
{
    public Guid PayoutBatchId { get; set; }
    public Guid? ApprovedByUserId { get; set; }
    public string? Status { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public string? Currency { get; set; }
    public decimal? TotalAmount { get; set; }
    public DateTime? ScheduledAt { get; set; }
    public DateTime? ReleasedAt { get; set; }
    public string? ProviderBatchRef { get; set; }
    public string? FailureReasonCode { get; set; }
}
