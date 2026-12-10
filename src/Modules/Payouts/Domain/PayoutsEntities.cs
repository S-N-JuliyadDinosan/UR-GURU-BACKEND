namespace URGuru.Modules.Payouts.Domain;

public enum TeacherEarningStatus
{
    Accrued = 0,
    EligibleForPayout = 1,
    PaidOut = 2,
    Voided = 3
}

public enum TeacherPayoutStatus
{
    Draft = 0,
    Approved = 1,
    Processed = 2,
    Cancelled = 3
}

public enum FinancialEntryType
{
    Debit = 1,
    Credit = 2
}

public sealed class TeacherEarning
{
    public Guid Id { get; set; }
    public Guid TeacherProfileId { get; set; }
    public Guid BatchId { get; set; }
    public Guid? OrderId { get; set; }
    public decimal EligibleCompletedHours { get; set; }
    public decimal GrossAmount { get; set; }
    public decimal CommissionAmount { get; set; }
    public decimal NetAmount { get; set; }
    public TeacherEarningStatus Status { get; set; } = TeacherEarningStatus.Accrued;
    public DateTimeOffset CalculatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class TeacherPayout
{
    public Guid Id { get; set; }
    public Guid TeacherProfileId { get; set; }
    public decimal Amount { get; set; }
    public string CurrencyCode { get; set; } = "LKR";
    public TeacherPayoutStatus Status { get; set; } = TeacherPayoutStatus.Draft;
    public Guid? ApprovedByAdminId { get; set; }
    public Guid? ProcessedByAdminId { get; set; }
    public string? BankReference { get; set; }
    public string? IdempotencyKey { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset? ProcessedAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public byte[]? RowVersion { get; set; }
}

public sealed class FinancialLedgerEntry
{
    public Guid Id { get; set; }
    public Guid TransactionGroupId { get; set; }
    public Guid? RelatedTransactionGroupId { get; set; }
    public Guid? RelatedOrderId { get; set; }
    public FinancialEntryType EntryType { get; set; }
    public string AccountCode { get; set; } = string.Empty;
    public decimal DebitAmount { get; set; }
    public decimal CreditAmount { get; set; }
    public string CurrencyCode { get; set; } = "LKR";
    public string SourceType { get; set; } = string.Empty; // Payment, Refund, Chargeback, Payout
    public Guid SourceId { get; set; }
    public string? Description { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}
