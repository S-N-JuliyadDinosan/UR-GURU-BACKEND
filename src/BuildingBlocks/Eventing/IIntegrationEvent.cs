namespace URGuru.BuildingBlocks.Eventing;

// Contract only. A durable transaction-bound outbox implementation is NOT yet provided.
public interface IIntegrationEvent
{
    Guid EventId { get; }
    DateTimeOffset OccurredAtUtc { get; }
}
