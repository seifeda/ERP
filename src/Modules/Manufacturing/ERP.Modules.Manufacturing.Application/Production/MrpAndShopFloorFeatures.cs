using ERP.Modules.Inventory.Contracts;
using ERP.Modules.Manufacturing.Application.Abstractions;
using ERP.Modules.Manufacturing.Domain.Production;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Manufacturing.Application.Production;

public sealed record MrpComponentRequirementDto(
    Guid ComponentStockItemId,
    string ComponentLabel,
    decimal RequiredQty,
    decimal OnHandQty,
    decimal ShortageQty,
    string RecommendedAction);

public sealed record MrpPlanDto(
    Guid BomId,
    string BomCode,
    string ProductLabel,
    decimal DemandQuantity,
    bool CanFulfillFromStock,
    IReadOnlyList<MrpComponentRequirementDto> Requirements);

public sealed record ShopFloorLogDto(
    Guid Id,
    Guid ProductionOrderId,
    string OrderNumber,
    Guid? WorkCenterId,
    string? WorkCenterCode,
    string OperatorName,
    decimal LaborHours,
    decimal MachineHours,
    string? Notes,
    DateTimeOffset LoggedAt);

public sealed record RunMrpQuery(Guid BomId, decimal DemandQuantity, Guid? WarehouseId = null) : IQuery<MrpPlanDto>;

public sealed class RunMrpHandler(IManufacturingDbContext db, IInventoryStockContract inventory)
    : IRequestHandler<RunMrpQuery, Result<MrpPlanDto>>
{
    public async Task<Result<MrpPlanDto>> Handle(RunMrpQuery request, CancellationToken ct)
    {
        if (request.DemandQuantity <= 0m)
            return Error.Validation("manufacturing.mrp.demand_invalid", "Demand quantity must be positive.");

        var bom = await db.Boms.AsNoTracking().Include(b => b.Lines).FirstOrDefaultAsync(b => b.Id == request.BomId, ct);
        if (bom is null) return Error.NotFound("manufacturing.bom.not_found", "BOM not found.");

        var requirements = new List<MrpComponentRequirementDto>(bom.Lines.Count);
        foreach (var line in bom.Lines)
        {
            var required = decimal.Round(line.QtyRequired * request.DemandQuantity, 4, MidpointRounding.AwayFromZero);
            var onHand = await inventory.GetOnHandQuantityAsync(line.ComponentStockItemId, request.WarehouseId, ct);
            var shortage = Math.Max(0m, required - onHand);
            var action = shortage > 0m ? $"Procure {shortage:N2} units" : "Sufficient stock";
            requirements.Add(new MrpComponentRequirementDto(line.ComponentStockItemId, line.ComponentLabel, required, onHand, shortage, action));
        }

        return new MrpPlanDto(bom.Id, bom.Code, bom.ProductLabel, request.DemandQuantity,
            requirements.All(r => r.ShortageQty == 0m), requirements);
    }
}

public sealed record LogShopFloorTimeCommand(
    Guid ProductionOrderId,
    Guid? WorkCenterId,
    string OperatorName,
    decimal LaborHours,
    decimal MachineHours,
    string? Notes = null) : ICommand<ShopFloorLogDto>;

public sealed class LogShopFloorTimeValidator : AbstractValidator<LogShopFloorTimeCommand>
{
    public LogShopFloorTimeValidator()
    {
        RuleFor(x => x.ProductionOrderId).NotEmpty();
        RuleFor(x => x.OperatorName).NotEmpty().MaximumLength(150);
    }
}

public sealed class LogShopFloorTimeHandler(
    IManufacturingDbContext db,
    ITenantContext tenantContext,
    IDateTimeProvider clock) : IRequestHandler<LogShopFloorTimeCommand, Result<ShopFloorLogDto>>
{
    public async Task<Result<ShopFloorLogDto>> Handle(LogShopFloorTimeCommand request, CancellationToken ct)
    {
        var order = await db.ProductionOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == request.ProductionOrderId, ct);
        if (order is null) return Error.NotFound("manufacturing.order.not_found", "Production order not found.");

        string? wcCode = null;
        if (request.WorkCenterId.HasValue)
        {
            var wc = await db.WorkCenters.AsNoTracking().FirstOrDefaultAsync(w => w.Id == request.WorkCenterId.Value, ct);
            if (wc is null) return Error.NotFound("manufacturing.workcenter.not_found", "Work center not found.");
            wcCode = wc.Code;
        }

        var created = ShopFloorLog.Create(tenantContext.TenantId, order.Id, request.WorkCenterId,
            request.OperatorName, request.LaborHours, request.MachineHours, request.Notes, clock.UtcNow);
        if (created.IsFailure) return created.Error;

        db.ShopFloorLogs.Add(created.Value);
        await db.SaveChangesAsync(ct);

        var l = created.Value;
        return new ShopFloorLogDto(l.Id, l.ProductionOrderId, order.OrderNumber, l.WorkCenterId, wcCode,
            l.OperatorName, l.LaborHours, l.MachineHours, l.Notes, l.LoggedAt);
    }
}

public sealed record GetShopFloorLogsQuery(Guid? ProductionOrderId = null) : IQuery<IReadOnlyList<ShopFloorLogDto>>;

public sealed class GetShopFloorLogsHandler(IManufacturingDbContext db)
    : IRequestHandler<GetShopFloorLogsQuery, Result<IReadOnlyList<ShopFloorLogDto>>>
{
    public async Task<Result<IReadOnlyList<ShopFloorLogDto>>> Handle(GetShopFloorLogsQuery request, CancellationToken ct)
    {
        var query = db.ShopFloorLogs.AsNoTracking().AsQueryable();
        if (request.ProductionOrderId.HasValue)
            query = query.Where(x => x.ProductionOrderId == request.ProductionOrderId.Value);

        var logs = await query.OrderByDescending(x => x.LoggedAt).Take(100).ToListAsync(ct);
        var orders = await db.ProductionOrders.AsNoTracking().ToDictionaryAsync(o => o.Id, o => o.OrderNumber, ct);
        var wcs = await db.WorkCenters.AsNoTracking().ToDictionaryAsync(w => w.Id, w => w.Code, ct);

        return logs.Select(l => new ShopFloorLogDto(
            l.Id, l.ProductionOrderId, orders.GetValueOrDefault(l.ProductionOrderId, string.Empty),
            l.WorkCenterId, l.WorkCenterId.HasValue ? wcs.GetValueOrDefault(l.WorkCenterId.Value) : null,
            l.OperatorName, l.LaborHours, l.MachineHours, l.Notes, l.LoggedAt)).ToList();
    }
}
