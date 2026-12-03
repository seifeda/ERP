using ERP.Modules.SupplyChain.Application.Abstractions;
using ERP.Modules.SupplyChain.Contracts.Events;
using ERP.Modules.SupplyChain.Domain.Logistics;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.SupplyChain.Application.Logistics;

public sealed record CarrierDto(Guid Id, string Name, string ScacCode, bool IsActive);
public sealed record ShipmentDto(Guid Id, string TrackingNumber, Guid CarrierId, string CarrierName, string Origin, string Destination, DateOnly Eta, ShipmentStatus Status, decimal TotalLandedCost);

public sealed record CreateCarrierCommand(string Name, string ScacCode) : ICommand<CarrierDto>;
public sealed class CreateCarrierValidator : AbstractValidator<CreateCarrierCommand>
{
    public CreateCarrierValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.ScacCode).NotEmpty().MaximumLength(16);
    }
}

public sealed class CreateCarrierHandler(ISupplyChainDbContext db, ITenantContext tenantContext)
    : IRequestHandler<CreateCarrierCommand, Result<CarrierDto>>
{
    public async Task<Result<CarrierDto>> Handle(CreateCarrierCommand request, CancellationToken ct)
    {
        var created = Carrier.Create(tenantContext.TenantId, request.Name, request.ScacCode);
        if (created.IsFailure) return created.Error;
        var c = created.Value;
        db.Carriers.Add(c);
        await db.SaveChangesAsync(ct);
        return new CarrierDto(c.Id, c.Name, c.ScacCode, c.IsActive);
    }
}

public sealed record GetCarriersQuery : IQuery<IReadOnlyList<CarrierDto>>;
public sealed class GetCarriersHandler(ISupplyChainDbContext db) : IRequestHandler<GetCarriersQuery, Result<IReadOnlyList<CarrierDto>>>
{
    public async Task<Result<IReadOnlyList<CarrierDto>>> Handle(GetCarriersQuery request, CancellationToken ct) =>
        await db.Carriers.AsNoTracking().OrderBy(c => c.Name).Select(c => new CarrierDto(c.Id, c.Name, c.ScacCode, c.IsActive)).ToListAsync(ct);
}

public sealed record CreateShipmentCommand(
    string TrackingNumber,
    Guid CarrierId,
    string Origin,
    string Destination,
    DateOnly Eta,
    decimal FreightCost = 0m,
    decimal CustomsDuty = 0m,
    decimal InsuranceCost = 0m) : ICommand<ShipmentDto>;

public sealed class CreateShipmentHandler(ISupplyChainDbContext db, ITenantContext tenantContext)
    : IRequestHandler<CreateShipmentCommand, Result<ShipmentDto>>
{
    public async Task<Result<ShipmentDto>> Handle(CreateShipmentCommand request, CancellationToken ct)
    {
        var carrier = await db.Carriers.FirstOrDefaultAsync(c => c.Id == request.CarrierId, ct);
        if (carrier is null) return Error.NotFound("supplychain.carrier.not_found", "Carrier not found.");

        var created = Shipment.Create(tenantContext.TenantId, request.TrackingNumber, carrier.Id, request.Origin, request.Destination, request.Eta, request.FreightCost, request.CustomsDuty, request.InsuranceCost);
        if (created.IsFailure) return created.Error;

        var s = created.Value;
        db.Shipments.Add(s);
        await db.SaveChangesAsync(ct);
        return new ShipmentDto(s.Id, s.TrackingNumber, s.CarrierId, carrier.Name, s.Origin, s.Destination, s.Eta, s.Status, s.TotalLandedCost);
    }
}

public sealed record DispatchShipmentCommand(Guid ShipmentId) : ICommand;
public sealed class DispatchShipmentHandler(ISupplyChainDbContext db, ITenantContext tenantContext)
    : IRequestHandler<DispatchShipmentCommand, Result>
{
    public async Task<Result> Handle(DispatchShipmentCommand request, CancellationToken ct)
    {
        var s = await db.Shipments.FirstOrDefaultAsync(x => x.Id == request.ShipmentId, ct);
        if (s is null) return Error.NotFound("supplychain.shipment.not_found", "Shipment not found.");
        var res = s.Dispatch();
        if (res.IsFailure) return res;
        db.StageIntegrationEvent(new ShipmentDispatched(tenantContext.TenantId, s.Id, s.TrackingNumber, s.Origin, s.Destination));
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record DeliverShipmentCommand(Guid ShipmentId) : ICommand;
public sealed class DeliverShipmentHandler(ISupplyChainDbContext db)
    : IRequestHandler<DeliverShipmentCommand, Result>
{
    public async Task<Result> Handle(DeliverShipmentCommand request, CancellationToken ct)
    {
        var s = await db.Shipments.FirstOrDefaultAsync(x => x.Id == request.ShipmentId, ct);
        if (s is null) return Error.NotFound("supplychain.shipment.not_found", "Shipment not found.");
        var res = s.MarkDelivered();
        if (res.IsFailure) return res;
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record GetShipmentsQuery : IQuery<IReadOnlyList<ShipmentDto>>;
public sealed class GetShipmentsHandler(ISupplyChainDbContext db) : IRequestHandler<GetShipmentsQuery, Result<IReadOnlyList<ShipmentDto>>>
{
    public async Task<Result<IReadOnlyList<ShipmentDto>>> Handle(GetShipmentsQuery request, CancellationToken ct)
    {
        var list = await db.Shipments.AsNoTracking().OrderByDescending(s => s.Eta).Take(100).ToListAsync(ct);
        var carriers = await db.Carriers.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        return list.Select(s => new ShipmentDto(s.Id, s.TrackingNumber, s.CarrierId, carriers.GetValueOrDefault(s.CarrierId, string.Empty), s.Origin, s.Destination, s.Eta, s.Status, s.TotalLandedCost)).ToList();
    }
}
