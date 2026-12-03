using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.SupplyChain.Domain.Logistics;

public enum ShipmentStatus { Planned = 0, Dispatched = 1, Delayed = 2, Delivered = 3 }

public sealed class Carrier : AggregateRoot, IAuditable
{
    private Carrier() { }

    public string Name { get; private set; } = string.Empty;
    public string ScacCode { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;

    public static Result<Carrier> Create(Guid tenantId, string name, string scacCode)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(scacCode))
        {
            return Error.Validation("supplychain.carrier.invalid", "Carrier name and SCAC code are required.");
        }

        var c = new Carrier { Name = name.Trim(), ScacCode = scacCode.Trim().ToUpperInvariant(), IsActive = true };
        c.AssignTenant(tenantId);
        return c;
    }
}

public sealed class Shipment : AggregateRoot, IAuditable
{
    private Shipment() { }

    public string TrackingNumber { get; private set; } = string.Empty;
    public Guid CarrierId { get; private set; }
    public string Origin { get; private set; } = string.Empty;
    public string Destination { get; private set; } = string.Empty;
    public DateOnly Eta { get; private set; }
    public ShipmentStatus Status { get; private set; } = ShipmentStatus.Planned;
    public decimal FreightCost { get; private set; }
    public decimal CustomsDuty { get; private set; }
    public decimal InsuranceCost { get; private set; }

    public decimal TotalLandedCost => FreightCost + CustomsDuty + InsuranceCost;

    public static Result<Shipment> Create(
        Guid tenantId,
        string trackingNumber,
        Guid carrierId,
        string origin,
        string destination,
        DateOnly eta,
        decimal freightCost = 0m,
        decimal customsDuty = 0m,
        decimal insuranceCost = 0m)
    {
        if (string.IsNullOrWhiteSpace(trackingNumber) || carrierId == Guid.Empty || string.IsNullOrWhiteSpace(origin) || string.IsNullOrWhiteSpace(destination))
        {
            return Error.Validation("supplychain.shipment.invalid", "Tracking number, carrier, origin, and destination are required.");
        }

        var s = new Shipment
        {
            TrackingNumber = trackingNumber.Trim().ToUpperInvariant(),
            CarrierId = carrierId,
            Origin = origin.Trim(),
            Destination = destination.Trim(),
            Eta = eta,
            FreightCost = decimal.Round(Math.Max(0m, freightCost), 4),
            CustomsDuty = decimal.Round(Math.Max(0m, customsDuty), 4),
            InsuranceCost = decimal.Round(Math.Max(0m, insuranceCost), 4),
            Status = ShipmentStatus.Planned
        };
        s.AssignTenant(tenantId);
        return s;
    }

    public Result Dispatch()
    {
        if (Status != ShipmentStatus.Planned) return Error.Conflict("supplychain.shipment.not_planned", "Only planned shipments can be dispatched.");
        Status = ShipmentStatus.Dispatched;
        return Result.Success();
    }

    public Result MarkDelivered()
    {
        if (Status is not (ShipmentStatus.Dispatched or ShipmentStatus.Delayed)) return Error.Conflict("supplychain.shipment.not_in_transit", "Shipment must be in transit.");
        Status = ShipmentStatus.Delivered;
        return Result.Success();
    }
}
