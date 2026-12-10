namespace ERP.SharedKernel.Messaging;

public interface IIntegrationEvent
{
    Guid EventId { get; }
    DateTimeOffset OccurredAt { get; }
    Guid TenantId { get; }
    string Module { get; }
    string EventName { get; }
}

public sealed record IntegrationEventEnvelope(Guid EventId, Guid TenantId, string Topic, string EventType, string PayloadJson, DateTimeOffset OccurredAt);

public interface IIntegrationEventObserver
{
    Task ObserveAsync(IntegrationEventEnvelope integrationEvent, CancellationToken ct = default);
}

public abstract record IntegrationEvent(Guid TenantId, string Module, string EventName) : IIntegrationEvent
{
    public Guid EventId { get; init; } = Guid.CreateVersion7();
    public DateTimeOffset OccurredAt { get; init; } = DateTimeOffset.UtcNow;
}

public interface IIntegrationEventHandler<in TEvent>
    where TEvent : IIntegrationEvent
{
    Task HandleAsync(TEvent integrationEvent, CancellationToken ct);
}

public interface IEventBus
{
    Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken ct = default)
        where TEvent : IIntegrationEvent;

    Task PublishRawAsync(
        string topic,
        string key,
        string eventType,
        string payloadJson,
        CancellationToken ct = default);
}
