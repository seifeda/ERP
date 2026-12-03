using System.Text.Json;
using Confluent.Kafka;
using ERP.SharedKernel.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ERP.BuildingBlocks.Messaging;

public sealed class MessagingOptions
{
    public const string SectionName = "Messaging";
    public string Transport { get; set; } = "InProcess"; // InProcess | Kafka
    public string KafkaBootstrapServers { get; set; } = "localhost:9092";
    public string TopicPrefix { get; set; } = "erp";
}

public sealed partial class InProcessEventBus(
    IServiceScopeFactory scopeFactory,
    ILogger<InProcessEventBus> logger) : IEventBus
{
    [LoggerMessage(Level = LogLevel.Debug, Message = "Published integration event {EventName} ({EventId}) in-process")]
    private static partial void LogInProcessEvent(ILogger logger, string eventName, Guid eventId);

    [LoggerMessage(Level = LogLevel.Debug, Message = "InProcess raw event {EventType} on topic {Topic} with key {Key}")]
    private static partial void LogInProcessRaw(ILogger logger, string eventType, string topic, string key);

    public async Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken ct = default)
        where TEvent : IIntegrationEvent
    {
        using var scope = scopeFactory.CreateScope();
        var handlers = scope.ServiceProvider.GetServices<IIntegrationEventHandler<TEvent>>();
        foreach (var handler in handlers)
        {
            await handler.HandleAsync(integrationEvent, ct);
        }

        LogInProcessEvent(logger, integrationEvent.EventName, integrationEvent.EventId);
    }

    public Task PublishRawAsync(
        string topic,
        string key,
        string eventType,
        string payloadJson,
        CancellationToken ct = default)
    {
        LogInProcessRaw(logger, eventType, topic, key);
        return Task.CompletedTask;
    }
}

public sealed partial class KafkaEventBus(
    IOptions<MessagingOptions> options,
    ILogger<KafkaEventBus> logger) : IEventBus, IDisposable
{
    [LoggerMessage(Level = LogLevel.Debug, Message = "Published event {EventType} to Kafka {Topic} [{Partition}]@{Offset}")]
    private static partial void LogKafkaPublished(ILogger logger, string eventType, string topic, int partition, long offset);

    private readonly Lazy<IProducer<string, string>> _producer = new(() =>
    {
        var config = new ProducerConfig
        {
            BootstrapServers = options.Value.KafkaBootstrapServers,
            Acks = Acks.All,
            EnableIdempotence = true
        };
        return new ProducerBuilder<string, string>(config).Build();
    });

    public async Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken ct = default)
        where TEvent : IIntegrationEvent
    {
        var topic = $"{options.Value.TopicPrefix}.{integrationEvent.Module}.{integrationEvent.EventName}";
        var payload = JsonSerializer.Serialize(integrationEvent);
        await PublishRawAsync(topic, integrationEvent.TenantId.ToString(), typeof(TEvent).FullName!, payload, ct);
    }

    public async Task PublishRawAsync(
        string topic,
        string key,
        string eventType,
        string payloadJson,
        CancellationToken ct = default)
    {
        var message = new Message<string, string>
        {
            Key = key,
            Value = payloadJson,
            Headers =
            [
                new Header("event-type", System.Text.Encoding.UTF8.GetBytes(eventType))
            ]
        };

        var result = await _producer.Value.ProduceAsync(topic, message, ct);
        LogKafkaPublished(logger, eventType, topic, result.Partition.Value, result.Offset.Value);
    }

    public void Dispose()
    {
        if (_producer.IsValueCreated)
        {
            _producer.Value.Flush(TimeSpan.FromSeconds(5));
            _producer.Value.Dispose();
        }
    }
}
