namespace URGuru.Modules.Commerce.Domain.Entities;

public sealed class PaymentAttempt
{
    public Guid PaymentAttemptId { get; set; }
    public Guid? OrderId { get; set; }
    public string? Provider { get; set; }
    public string? ProviderRef { get; set; }
    public string? Status { get; set; }
    public DateTime? CreatedAt { get; set; }
    public decimal? Amount { get; set; }
    public string? Currency { get; set; }
    public string? MethodCode { get; set; }
    public DateTime? InitiatedAt { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public string? FailureCode { get; set; }
    public string? IdempotencyKey { get; set; }
}
