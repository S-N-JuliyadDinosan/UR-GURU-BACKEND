namespace URGuru.Modules.Commerce.Domain.Entities;

public sealed class PaymentWebhookEvent
{
    public Guid WebhookId { get; set; }
    public string? Provider { get; set; }
    public string? ProviderEventId { get; set; }
    public Guid? PaymentAttemptId { get; set; }
    public bool? Verified { get; set; }
    public DateTime? ReceivedAt { get; set; }
    public string? EventStatus { get; set; }
    public string? PayloadHash { get; set; }
    public DateTime? SignatureVerifiedAt { get; set; }
    public DateTime? ProcessedAt { get; set; }
    public string? FailureReasonCode { get; set; }
}
