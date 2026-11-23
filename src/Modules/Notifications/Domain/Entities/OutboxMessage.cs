namespace URGuru.Modules.Notifications.Domain.Entities;

public sealed class OutboxMessage
{
    public Guid OutboxId { get; set; }
    public string? OwningModule { get; set; }
    public string? EventType { get; set; }
    public Guid? AggregateId { get; set; }
    public string? PayloadRef { get; set; }
    public DateTime? ProcessedAt { get; set; }
    public DateTime? OccurredAt { get; set; }
    public DateTime? PublishedAt { get; set; }
    public int? RetryCount { get; set; }
    public DateTime? NextAttemptAt { get; set; }
    public string? CorrelationId { get; set; }
    public string? LastErrorRef { get; set; }
}
