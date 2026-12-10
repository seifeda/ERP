using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ERP.BuildingBlocks.Persistence;

public sealed record OutboxDbContextEntry(Type DbContextType);

public interface IOutboxDbContextAccessor
{
    IEnumerable<Type> DbContextTypes { get; }
}

public sealed class OutboxDbContextRegistry(IEnumerable<OutboxDbContextEntry> entries) : IOutboxDbContextAccessor
{
    public IEnumerable<Type> DbContextTypes { get; } = entries.Select(e => e.DbContextType).Distinct().ToList();
}

public sealed partial class OutboxRelayService(
    IServiceScopeFactory scopeFactory,
    IOutboxDbContextAccessor registry,
    IEventBus eventBus,
    IDateTimeProvider clock,
    ILogger<OutboxRelayService> logger) : BackgroundService
{
    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled error in OutboxRelayService")]
    private static partial void LogOutboxUnhandledError(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to relay outbox message {MessageId}")]
    private static partial void LogOutboxRelayFailed(ILogger logger, Exception exception, Guid messageId);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessBatchAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                LogOutboxUnhandledError(logger, ex);
            }

            await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
        }
    }

    internal async Task ProcessBatchAsync(CancellationToken ct)
    {
        foreach (var dbContextType in registry.DbContextTypes)
        {
            using var scope = scopeFactory.CreateScope();
            if (scope.ServiceProvider.GetService(dbContextType) is not ModuleDbContext db)
            {
                continue;
            }

            var pending = await db.OutboxMessages
                .Where(m => m.ProcessedAt == null && m.RetryCount < 10)
                .OrderBy(m => m.OccurredAt)
                .Take(50)
                .ToListAsync(ct);

            if (pending.Count == 0)
            {
                continue;
            }

            foreach (var message in pending)
            {
                try
                {
                    var envelope = new IntegrationEventEnvelope(message.Id, message.TenantId, message.Topic, message.EventType, message.PayloadJson, message.OccurredAt);
                    foreach (var observer in scope.ServiceProvider.GetServices<IIntegrationEventObserver>())
                    {
                        await observer.ObserveAsync(envelope, ct);
                    }

                    await eventBus.PublishRawAsync(
                        message.Topic,
                        message.TenantId.ToString(),
                        message.EventType,
                        message.PayloadJson,
                        ct);

                    message.ProcessedAt = clock.UtcNow;
                    message.Error = null;
                }
                catch (Exception ex)
                {
                    message.RetryCount++;
                    message.Error = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
                    LogOutboxRelayFailed(logger, ex, message.Id);
                }
            }

            await db.SaveChangesAsync(ct);
        }
    }
}
