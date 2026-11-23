namespace URGuru.Modules.Commerce.Domain.Entities;

public sealed class LedgerTransaction
{
    public Guid LedgerTransactionId { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? RefundId { get; set; }
    public string? Reference { get; set; }
    public DateTime? OccurredAt { get; set; }
    public string? TransactionType { get; set; }
    public string? Currency { get; set; }
    public DateTime? CreatedAt { get; set; }
    public string? IdempotencyKey { get; set; }
}
