using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Platform.Domain.Automation;

public sealed class WebhookDelivery : AggregateRoot
{
    private WebhookDelivery() { }

    public Guid WebhookId { get; private set; }
    public string EventType { get; private set; } = string.Empty;
    public string TargetUrl { get; private set; } = string.Empty;
    public string PayloadJson { get; private set; } = string.Empty;
    public string HmacSignature { get; private set; } = string.Empty;
    public string Status { get; private set; } = "SignedQueued";
    public DateTimeOffset DispatchedAt { get; private set; }

    public static WebhookDelivery Create(
        Guid tenantId, Guid webhookId, string eventType, string targetUrl, string payloadJson, string hmacSignature, DateTimeOffset now)
    {
        var d = new WebhookDelivery
        {
            WebhookId = webhookId,
            EventType = eventType,
            TargetUrl = targetUrl,
            PayloadJson = payloadJson,
            HmacSignature = hmacSignature,
            Status = "SignedQueued",
            DispatchedAt = now
        };
        d.AssignTenant(tenantId);
        return d;
    }
}

public sealed class DocumentAttachment : AggregateRoot, IAuditable
{
    private DocumentAttachment() { }

    public string Module { get; private set; } = string.Empty;
    public Guid EntityId { get; private set; }
    public string FileName { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = "application/octet-stream";
    public string StorageKey { get; private set; } = string.Empty;
    public long SizeBytes { get; private set; }

    public static Result<DocumentAttachment> Create(
        Guid tenantId, string module, Guid entityId, string fileName, string contentType, string storageKey, long sizeBytes)
    {
        if (string.IsNullOrWhiteSpace(module) || entityId == Guid.Empty || string.IsNullOrWhiteSpace(fileName))
            return Error.Validation("platform.attachment.invalid", "Module, entity ID, and file name are required.");
        if (sizeBytes < 0)
            return Error.Validation("platform.attachment.size_invalid", "File size cannot be negative.");

        var entity = new DocumentAttachment
        {
            Module = module.Trim(),
            EntityId = entityId,
            FileName = fileName.Trim(),
            ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType.Trim(),
            StorageKey = string.IsNullOrWhiteSpace(storageKey) ? $"uploads/{entityId}/{fileName.Trim()}" : storageKey.Trim(),
            SizeBytes = sizeBytes
        };
        entity.AssignTenant(tenantId);
        return entity;
    }
}
