using ERP.SharedKernel.Messaging;

namespace ERP.Modules.SupplyChain.Contracts.Events;

public sealed record ShipmentDispatched(
    Guid TenantId,
    Guid ShipmentId,
    string TrackingNumber,
    string Origin,
    string Destination)
    : IntegrationEvent(TenantId, "supplychain", "shipment-dispatched");

public sealed record ShipmentDelayed(
    Guid TenantId,
    Guid ShipmentId,
    string TrackingNumber,
    string Reason)
    : IntegrationEvent(TenantId, "supplychain", "shipment-delayed");
