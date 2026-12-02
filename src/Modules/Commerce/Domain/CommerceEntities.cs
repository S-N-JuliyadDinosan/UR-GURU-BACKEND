namespace URGuru.Modules.Commerce.Domain;

public enum OrderStatus
{
    Pending = 0,
    Paid = 1,
    Cancelled = 2,
    Expired = 3,
    Refunded = 4,
    ReconciliationRequired = 5,
    Chargedback = 6
}

public enum PaymentStatus
{
    Pending = 0,
    Completed = 1,
    Failed = 2,
    Refunded = 3,
    Cancelled = 4,
    Chargedback = 5,
    ReconciliationRequired = 6
}

public enum PaymentEventProcessingStatus
{
    Received = 0,
    Processed = 1,
    Ignored = 2,
    Failed = 3
}

public enum RefundStatus
{
    Requested = 0,
    Approved = 1,
    Rejected = 2,
    Processed = 3
}

public sealed class Order
{
    public Guid Id { get; set; }
    public Guid StudentId { get; set; }
    public Guid BatchId { get; set; }
    public Guid PricingPolicyId { get; set; }
    public PricingPolicy PricingPolicy { get; set; } = null!;
    public decimal HourlyRateSnapshot { get; set; }
    public decimal BillableHoursSnapshot { get; set; }
    public int TotalSessionsSnapshot { get; set; }
    public decimal SubtotalAmount { get; set; }
    public decimal PlatformFeeAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal Amount { get; set; }
    public string CurrencyCode { get; set; } = "LKR";
    public string? ClassTitleSnapshot { get; set; }
    public string? BatchNameSnapshot { get; set; }
    public DateOnly? AccessStartsOnSnapshot { get; set; }
    public DateOnly? AccessEndsOnSnapshot { get; set; }
    public string? RefundTermsSnapshot { get; set; }
    public string? ReconciliationReason { get; set; }
    public string? ClientRequestId { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.Pending;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ExpiresAtUtc { get; set; }
    public DateTimeOffset? PaidAtUtc { get; set; }
    public byte[]? RowVersion { get; set; }

    public ICollection<Payment> Payments { get; set; } = new List<Payment>();
    public ICollection<Refund> Refunds { get; set; } = new List<Refund>();
}

public sealed class Payment
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public Order Order { get; set; } = null!;
    public string ProviderName { get; set; } = "PayHere";
    public string ProviderTransactionId { get; set; } = string.Empty;
    public string? ProviderMethod { get; set; }
    public decimal Amount { get; set; }
    public string CurrencyCode { get; set; } = "LKR";
    public PaymentStatus Status { get; set; } = PaymentStatus.Pending;
    public int? LastProviderStatusCode { get; set; }
    public string? StatusMessage { get; set; }
    public string? IdempotencyKey { get; set; }
    public DateTimeOffset? VerifiedAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAtUtc { get; set; }
    public byte[]? RowVersion { get; set; }

    public ICollection<PaymentEvent> PaymentEvents { get; set; } = new List<PaymentEvent>();
    public ICollection<Refund> Refunds { get; set; } = new List<Refund>();
}

public sealed class PaymentEvent
{
    public Guid Id { get; set; }
    public Guid? PaymentId { get; set; }
    public Payment? Payment { get; set; }
    public Guid? OrderId { get; set; }
    public string ProviderName { get; set; } = "PayHere";
    public string ProviderEventId { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;
    public int? ProviderStatusCode { get; set; }
    public string? DiagnosticMessage { get; set; }
    public DateTimeOffset ReceivedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ProcessedAtUtc { get; set; }
    public PaymentEventProcessingStatus ProcessingStatus { get; set; } = PaymentEventProcessingStatus.Received;
}

public sealed class Refund
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public Order Order { get; set; } = null!;
    public Guid PaymentId { get; set; }
    public Payment Payment { get; set; } = null!;
    public Guid RequestedByUserId { get; set; }
    public string Reason { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public RefundStatus Status { get; set; } = RefundStatus.Requested;
    public Guid? ReviewedByAdminId { get; set; }
    public DateTimeOffset? ReviewedAtUtc { get; set; }
    public string? ReviewReason { get; set; }
    public DateTimeOffset? ProcessedAtUtc { get; set; }
    public string? ExternalReference { get; set; }
    public decimal? ActualRefundedAmount { get; set; }
    public string? CurrencyCode { get; set; }
    public DateTimeOffset? CompletedAtUtc { get; set; }
    public Guid? CompletedByAdminId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public byte[]? RowVersion { get; set; }
}
