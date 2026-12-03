namespace ERP.BuildingBlocks.Persistence;

public sealed class OutboxMessage
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid TenantId { get; init; }
    public string Topic { get; init; } = string.Empty;
    public string EventType { get; init; } = string.Empty;
    public string PayloadJson { get; init; } = string.Empty;
    public DateTimeOffset OccurredAt { get; init; }
    public DateTimeOffset? ProcessedAt { get; set; }
    public int RetryCount { get; set; }
    public string? Error { get; set; }
}

public sealed class InboxMessage
{
    public Guid EventId { get; init; }
    public string Consumer { get; init; } = string.Empty;
    public DateTimeOffset ProcessedAt { get; init; }
}
