using ERP.SharedKernel.Messaging;

namespace ERP.SharedKernel.Events;

public sealed record AuditEventRecorded(
    Guid TenantId,
    string ActorId,
    string SourceModule,
    string EntityName,
    string EntityId,
    string Action,
    string? BeforeJson,
    string? AfterJson)
    : IntegrationEvent(TenantId, SourceModule, "audit-event-recorded");
