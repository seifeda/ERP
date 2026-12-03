using ERP.SharedKernel.Messaging;

namespace ERP.Modules.Manufacturing.Contracts.Events;

public sealed record ProductionOrderReleased(
    Guid TenantId,
    Guid ProductionOrderId,
    string OrderNumber,
    Guid ProductStockItemId,
    decimal TargetQty)
    : IntegrationEvent(TenantId, "manufacturing", "production-order-released");

public sealed record ProductionCompleted(
    Guid TenantId,
    Guid ProductionOrderId,
    string OrderNumber,
    Guid ProductStockItemId,
    decimal CompletedQty,
    decimal ScrapQty)
    : IntegrationEvent(TenantId, "manufacturing", "production-completed");
