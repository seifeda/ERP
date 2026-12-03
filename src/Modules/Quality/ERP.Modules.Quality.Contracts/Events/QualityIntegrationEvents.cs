using ERP.SharedKernel.Messaging;

namespace ERP.Modules.Quality.Contracts.Events;

public sealed record InspectionFailed(
    Guid TenantId,
    Guid InspectionId,
    Guid StockItemId,
    string ReferenceNumber,
    string DefectSummary)
    : IntegrationEvent(TenantId, "quality", "inspection-failed");

public sealed record CapaClosed(
    Guid TenantId,
    Guid CapaId,
    Guid NcrId)
    : IntegrationEvent(TenantId, "quality", "capa-closed");
