namespace URGuru.Modules.Payouts.Domain.Entities;

public sealed class PayoutItem
{
    public Guid PayoutItemId { get; set; }
    public Guid? PayoutBatchId { get; set; }
    public Guid? EarningId { get; set; }
    public decimal? Amount { get; set; }
    public string? BankReference { get; set; }
    public string? Status { get; set; }
    public DateTime? PaidAt { get; set; }
    public string? FailureCode { get; set; }
    public string? PayeeSnapshotRef { get; set; }
}
