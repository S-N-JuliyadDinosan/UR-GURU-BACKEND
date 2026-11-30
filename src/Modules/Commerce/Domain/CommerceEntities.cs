namespace URGuru.Modules.Commerce.Domain;

public enum OrderStatus
{
    Pending = 0,
    Paid = 1,
    Cancelled = 2,
    Expired = 3,
    Refunded = 4
}

public enum PaymentStatus
{
    Pending = 0,
    Completed = 1,
    Failed = 2,
    Refunded = 3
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
    Processed = 3,
    InformationRequested = 4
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
    public decimal Amount { get; set; }
    public string CurrencyCode { get; set; } = "LKR";
    public OrderStatus Status { get; set; } = OrderStatus.Pending;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ExpiresAtUtc { get; set; }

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
    public decimal Amount { get; set; }
    public string CurrencyCode { get; set; } = "LKR";
    public PaymentStatus Status { get; set; } = PaymentStatus.Pending;
    public DateTimeOffset? VerifiedAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    /// <summary>Finance review flag (suspicious or disputed transaction).</summary>
    public DateTimeOffset? FlaggedAtUtc { get; set; }
    public string? FlagReason { get; set; }
    /// <summary>Manual reconciliation sign-off against the gateway statement.</summary>
    public DateTimeOffset? ReconciledAtUtc { get; set; }
    public Guid? ReconciledByAdminId { get; set; }
    public ICollection<PaymentEvent> PaymentEvents { get; set; } = new List<PaymentEvent>();
    public ICollection<Refund> Refunds { get; set; } = new List<Refund>();
}

public sealed class PaymentEvent
{
    public Guid Id { get; set; }
    public Guid? PaymentId { get; set; }
    public Payment? Payment { get; set; }
    public string ProviderName { get; set; } = "PayHere";
    public string ProviderEventId { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;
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
    public DateTimeOffset? ProcessedAtUtc { get; set; }
    public string? ExternalReference { get; set; }
    /// <summary>What the admin asked the student to clarify (status InformationRequested).</summary>
    public string? InformationRequest { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}
