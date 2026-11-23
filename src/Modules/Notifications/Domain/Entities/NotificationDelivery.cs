namespace URGuru.Modules.Notifications.Domain.Entities;

public sealed class NotificationDelivery
{
    public Guid DeliveryId { get; set; }
    public Guid? NotificationId { get; set; }
    public string? Channel { get; set; }
    public string? ProviderRef { get; set; }
    public string? Status { get; set; }
    public int? AttemptCount { get; set; }
    public DateTime? NextRetryAt { get; set; }
    public DateTime? LastAttemptAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public string? FailureCode { get; set; }
}
