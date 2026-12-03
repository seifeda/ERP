using ERP.SharedKernel.Messaging;

namespace ERP.Modules.Sales.Contracts.Events;

public sealed record SalesOrderConfirmed(
    Guid TenantId,
    Guid OrderId,
    string OrderNumber,
    Guid CustomerId,
    decimal TotalAmount,
    string Currency)
    : IntegrationEvent(TenantId, "sales", "sales-order-confirmed");

public sealed record OrderShipped(
    Guid TenantId,
    Guid OrderId,
    string OrderNumber,
    DateTimeOffset ShippedAt)
    : IntegrationEvent(TenantId, "sales", "order-shipped");
