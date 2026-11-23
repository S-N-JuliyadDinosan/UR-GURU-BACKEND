namespace URGuru.Modules.Commerce.Domain.Entities;

public sealed class LedgerEntry
{
    public Guid LedgerEntryId { get; set; }
    public Guid? LedgerTransactionId { get; set; }
    public Guid? OrderItemId { get; set; }
    public Guid? RefundId { get; set; }
    public string? AccountCode { get; set; }
    public decimal? Debit { get; set; }
    public decimal? Credit { get; set; }
    public DateTime? OccurredAt { get; set; }
    public string? Currency { get; set; }
    public string? EntryMemo { get; set; }
    public string? ReversalReference { get; set; }
}
