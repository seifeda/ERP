namespace ERP.SharedKernel.Messaging;

public interface IIntegrationEvent
{
    Guid EventId { get; }
    DateTimeOffset OccurredAt { get; }
    Guid TenantId { get; }
    string Module { get; }
    string EventName { get; }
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
