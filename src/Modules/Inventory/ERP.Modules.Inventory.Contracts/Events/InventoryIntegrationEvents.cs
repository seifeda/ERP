using ERP.SharedKernel.Messaging;

namespace ERP.Modules.Inventory.Contracts.Events;

public sealed record StockReserved(
    Guid TenantId,
    Guid StockItemId,
    Guid WarehouseId,
    decimal Quantity,
    string Reference)
    : IntegrationEvent(TenantId, "inventory", "stock-reserved");

public sealed record StockLevelLow(
    Guid TenantId,
    Guid StockItemId,
    string Sku,
    decimal QtyAvailable,
    decimal ReorderPoint)
    : IntegrationEvent(TenantId, "inventory", "stock-level-low");

public sealed record InventoryAdjusted(
    Guid TenantId,
    Guid StockItemId,
    Guid WarehouseId,
    decimal QuantityDelta,
    string Reason)
    : IntegrationEvent(TenantId, "inventory", "inventory-adjusted");
