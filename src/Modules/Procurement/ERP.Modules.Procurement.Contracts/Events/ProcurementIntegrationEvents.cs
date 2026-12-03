using ERP.SharedKernel.Messaging;

namespace ERP.Modules.Procurement.Contracts.Events;

public sealed record PurchaseOrderApproved(
    Guid TenantId,
    Guid PurchaseOrderId,
    string PoNumber,
    Guid VendorId,
    decimal TotalAmount,
    string Currency)
    : IntegrationEvent(TenantId, "procurement", "purchase-order-approved");

public sealed record GoodsReceived(
    Guid TenantId,
    Guid GoodsReceiptId,
    Guid PurchaseOrderId,
    Guid WarehouseId,
    DateTimeOffset ReceivedAt)
    : IntegrationEvent(TenantId, "procurement", "goods-received");
