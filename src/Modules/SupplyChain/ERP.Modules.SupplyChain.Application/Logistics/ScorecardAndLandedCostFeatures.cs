using ERP.Modules.SupplyChain.Application.Abstractions;
using ERP.Modules.SupplyChain.Domain.Logistics;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.SupplyChain.Application.Logistics;

public sealed record SupplierScorecardDto(
    Guid Id,
    string VendorCode,
    string VendorName,
    string PeriodLabel,
    decimal OnTimeDeliveryPct,
    decimal QualityPassRatePct,
    int AverageLeadTimeDays,
    decimal CompositeScore);

public sealed record LandedCostAllocationDto(
    Guid ShipmentId,
    string TrackingNumber,
    decimal FreightCost,
    decimal CustomsDuty,
    decimal InsuranceCost,
    decimal TotalLandedCost,
    decimal UnitsReceived,
    decimal LandedCostPerUnit);

public sealed record RecordSupplierScorecardCommand(
    string VendorCode,
    string VendorName,
    string PeriodLabel,
    decimal OnTimeDeliveryPct,
    decimal QualityPassRatePct,
    int AverageLeadTimeDays) : ICommand<SupplierScorecardDto>;

public sealed class RecordSupplierScorecardValidator : AbstractValidator<RecordSupplierScorecardCommand>
{
    public RecordSupplierScorecardValidator()
    {
        RuleFor(x => x.VendorCode).NotEmpty().MaximumLength(40);
        RuleFor(x => x.VendorName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.PeriodLabel).NotEmpty().MaximumLength(32);
    }
}

public sealed class RecordSupplierScorecardHandler(ISupplyChainDbContext db, ITenantContext tenantContext)
    : IRequestHandler<RecordSupplierScorecardCommand, Result<SupplierScorecardDto>>
{
    public async Task<Result<SupplierScorecardDto>> Handle(RecordSupplierScorecardCommand request, CancellationToken ct)
    {
        var created = SupplierScorecard.Create(tenantContext.TenantId, request.VendorCode, request.VendorName,
            request.PeriodLabel, request.OnTimeDeliveryPct, request.QualityPassRatePct, request.AverageLeadTimeDays);
        if (created.IsFailure) return created.Error;

        db.SupplierScorecards.Add(created.Value);
        await db.SaveChangesAsync(ct);
        var s = created.Value;
        return new SupplierScorecardDto(s.Id, s.VendorCode, s.VendorName, s.PeriodLabel,
            s.OnTimeDeliveryPct, s.QualityPassRatePct, s.AverageLeadTimeDays, s.CompositeScore);
    }
}

public sealed record GetSupplierScorecardsQuery : IQuery<IReadOnlyList<SupplierScorecardDto>>;
public sealed class GetSupplierScorecardsHandler(ISupplyChainDbContext db)
    : IRequestHandler<GetSupplierScorecardsQuery, Result<IReadOnlyList<SupplierScorecardDto>>>
{
    public async Task<Result<IReadOnlyList<SupplierScorecardDto>>> Handle(GetSupplierScorecardsQuery request, CancellationToken ct)
    {
        var items = await db.SupplierScorecards.AsNoTracking().OrderByDescending(x => x.PeriodLabel).ThenBy(x => x.VendorCode).Take(100).ToListAsync(ct);
        return items.Select(s => new SupplierScorecardDto(s.Id, s.VendorCode, s.VendorName, s.PeriodLabel,
            s.OnTimeDeliveryPct, s.QualityPassRatePct, s.AverageLeadTimeDays, s.CompositeScore)).ToList();
    }
}

public sealed record CalculateLandedCostAllocationQuery(Guid ShipmentId, decimal UnitsReceived) : IQuery<LandedCostAllocationDto>;

public sealed class CalculateLandedCostAllocationHandler(ISupplyChainDbContext db)
    : IRequestHandler<CalculateLandedCostAllocationQuery, Result<LandedCostAllocationDto>>
{
    public async Task<Result<LandedCostAllocationDto>> Handle(CalculateLandedCostAllocationQuery request, CancellationToken ct)
    {
        if (request.UnitsReceived <= 0m)
            return Error.Validation("supplychain.landed.units_invalid", "Units received must be positive.");

        var shipment = await db.Shipments.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.ShipmentId, ct);
        if (shipment is null) return Error.NotFound("supplychain.shipment.not_found", "Shipment was not found.");

        var total = shipment.FreightCost + shipment.CustomsDuty + shipment.InsuranceCost;
        var perUnit = decimal.Round(total / request.UnitsReceived, 4, MidpointRounding.AwayFromZero);
        return new LandedCostAllocationDto(shipment.Id, shipment.TrackingNumber, shipment.FreightCost,
            shipment.CustomsDuty, shipment.InsuranceCost, total, request.UnitsReceived, perUnit);
    }
}
