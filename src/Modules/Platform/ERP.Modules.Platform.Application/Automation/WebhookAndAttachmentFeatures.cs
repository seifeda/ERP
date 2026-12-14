using System.Security.Cryptography;
using System.Text;
using ERP.Modules.Platform.Domain.Automation;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Platform.Application.Automation;

public sealed record WebhookDeliveryDto(Guid Id, Guid WebhookId, string EventType, string TargetUrl, string HmacSignature, string Status, DateTimeOffset CreatedAt);
public sealed record DocumentAttachmentDto(Guid Id, string Module, Guid EntityId, string FileName, string ContentType, string StorageKey, long SizeBytes);

public sealed record DispatchSignedWebhookCommand(Guid WebhookId, string PayloadJson, string SigningSecret) : ICommand<WebhookDeliveryDto>;
public sealed class DispatchSignedWebhookHandler(
    IPlatformDbContext db,
    ITenantContext tenantContext,
    IDateTimeProvider clock) : IRequestHandler<DispatchSignedWebhookCommand, Result<WebhookDeliveryDto>>
{
    public async Task<Result<WebhookDeliveryDto>> Handle(DispatchSignedWebhookCommand request, CancellationToken ct)
    {
        var hook = await db.Webhooks.AsNoTracking().FirstOrDefaultAsync(w => w.Id == request.WebhookId, ct);
        if (hook is null) return Error.NotFound("platform.webhook.not_found", "Webhook subscription not found.");

        var secretBytes = Encoding.UTF8.GetBytes(string.IsNullOrWhiteSpace(request.SigningSecret) ? "erp-dev-secret" : request.SigningSecret);
        var payloadBytes = Encoding.UTF8.GetBytes(request.PayloadJson ?? "{}");
        var hash = HMACSHA256.HashData(secretBytes, payloadBytes);
        var signature = $"sha256={Convert.ToHexStringLower(hash)}";

        var delivery = WebhookDelivery.Create(tenantContext.TenantId, hook.Id, hook.EventType, hook.TargetUrl, request.PayloadJson ?? "{}", signature, clock.UtcNow);
        db.WebhookDeliveries.Add(delivery);
        await db.SaveChangesAsync(ct);

        return new WebhookDeliveryDto(delivery.Id, delivery.WebhookId, delivery.EventType, delivery.TargetUrl, delivery.HmacSignature, delivery.Status, delivery.DispatchedAt);
    }
}

public sealed record GetWebhookDeliveriesQuery : IQuery<IReadOnlyList<WebhookDeliveryDto>>;
public sealed class GetWebhookDeliveriesHandler(IPlatformDbContext db) : IRequestHandler<GetWebhookDeliveriesQuery, Result<IReadOnlyList<WebhookDeliveryDto>>>
{
    public async Task<Result<IReadOnlyList<WebhookDeliveryDto>>> Handle(GetWebhookDeliveriesQuery request, CancellationToken ct) =>
        await db.WebhookDeliveries.AsNoTracking().OrderByDescending(x => x.DispatchedAt).Take(100)
            .Select(d => new WebhookDeliveryDto(d.Id, d.WebhookId, d.EventType, d.TargetUrl, d.HmacSignature, d.Status, d.DispatchedAt))
            .ToListAsync(ct);
}

public sealed record RegisterAttachmentCommand(string Module, Guid EntityId, string FileName, string ContentType, string StorageKey, long SizeBytes) : ICommand<DocumentAttachmentDto>;
public sealed class RegisterAttachmentHandler(IPlatformDbContext db, ITenantContext tenantContext) : IRequestHandler<RegisterAttachmentCommand, Result<DocumentAttachmentDto>>
{
    public async Task<Result<DocumentAttachmentDto>> Handle(RegisterAttachmentCommand request, CancellationToken ct)
    {
        var created = DocumentAttachment.Create(tenantContext.TenantId, request.Module, request.EntityId, request.FileName, request.ContentType, request.StorageKey, request.SizeBytes);
        if (created.IsFailure) return created.Error;

        db.DocumentAttachments.Add(created.Value);
        await db.SaveChangesAsync(ct);
        var a = created.Value;
        return new DocumentAttachmentDto(a.Id, a.Module, a.EntityId, a.FileName, a.ContentType, a.StorageKey, a.SizeBytes);
    }
}

public sealed record GetAttachmentsQuery(string? Module = null, Guid? EntityId = null) : IQuery<IReadOnlyList<DocumentAttachmentDto>>;
public sealed class GetAttachmentsHandler(IPlatformDbContext db) : IRequestHandler<GetAttachmentsQuery, Result<IReadOnlyList<DocumentAttachmentDto>>>
{
    public async Task<Result<IReadOnlyList<DocumentAttachmentDto>>> Handle(GetAttachmentsQuery request, CancellationToken ct)
    {
        var q = db.DocumentAttachments.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(request.Module)) q = q.Where(x => x.Module == request.Module.Trim());
        if (request.EntityId.HasValue) q = q.Where(x => x.EntityId == request.EntityId.Value);

        return await q.OrderByDescending(x => x.CreatedAt).Take(100)
            .Select(a => new DocumentAttachmentDto(a.Id, a.Module, a.EntityId, a.FileName, a.ContentType, a.StorageKey, a.SizeBytes))
            .ToListAsync(ct);
    }
}
