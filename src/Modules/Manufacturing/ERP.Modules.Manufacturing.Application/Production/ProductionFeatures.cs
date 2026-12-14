using ERP.Modules.Inventory.Contracts;
using ERP.Modules.Manufacturing.Application.Abstractions;
using ERP.Modules.Manufacturing.Contracts.Events;
using ERP.Modules.Manufacturing.Domain.Production;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Manufacturing.Application.Production;

public sealed record WorkCenterDto(Guid Id, string Code, string Name, decimal CapacityPerHour, bool IsActive);
public sealed record BomLineInput(Guid ComponentStockItemId, string ComponentLabel, decimal QtyRequired);
public sealed record BomLineDto(Guid Id, Guid ComponentStockItemId, string ComponentLabel, decimal QtyRequired);
public sealed record BomDto(Guid Id, string Code, Guid ProductStockItemId, string ProductLabel, int Version, bool IsActive, IReadOnlyList<BomLineDto> Lines);
public sealed record ProductionOrderDto(Guid Id, string OrderNumber, Guid BomId, string BomCode, string ProductLabel, Guid WarehouseId, decimal TargetQty, decimal CompletedQty, decimal ScrapQty, ProductionOrderStatus Status);

public sealed record CreateWorkCenterCommand(string Code, string Name, decimal CapacityPerHour) : ICommand<WorkCenterDto>;

public sealed class CreateWorkCenterValidator : AbstractValidator<CreateWorkCenterCommand>
{
    public CreateWorkCenterValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(32);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.CapacityPerHour).GreaterThan(0);
    }
}

public sealed class CreateWorkCenterHandler(IManufacturingDbContext db, ITenantContext tenantContext)
    : IRequestHandler<CreateWorkCenterCommand, Result<WorkCenterDto>>
{
    public async Task<Result<WorkCenterDto>> Handle(CreateWorkCenterCommand request, CancellationToken ct)
    {
        var created = WorkCenter.Create(tenantContext.TenantId, request.Code, request.Name, request.CapacityPerHour);
        if (created.IsFailure) return created.Error;

        var wc = created.Value;
        db.WorkCenters.Add(wc);
        await db.SaveChangesAsync(ct);
        return new WorkCenterDto(wc.Id, wc.Code, wc.Name, wc.CapacityPerHour, wc.IsActive);
    }
}

public sealed record GetWorkCentersQuery : IQuery<IReadOnlyList<WorkCenterDto>>;

public sealed class GetWorkCentersHandler(IManufacturingDbContext db)
    : IRequestHandler<GetWorkCentersQuery, Result<IReadOnlyList<WorkCenterDto>>>
{
    public async Task<Result<IReadOnlyList<WorkCenterDto>>> Handle(GetWorkCentersQuery request, CancellationToken ct) =>
        await db.WorkCenters.AsNoTracking().OrderBy(w => w.Code)
            .Select(w => new WorkCenterDto(w.Id, w.Code, w.Name, w.CapacityPerHour, w.IsActive))
            .ToListAsync(ct);
}

public sealed record CreateBomCommand(string Code, Guid ProductStockItemId, string ProductLabel, IReadOnlyList<BomLineInput> Lines) : ICommand<BomDto>;

public sealed class CreateBomHandler(IManufacturingDbContext db, ITenantContext tenantContext)
    : IRequestHandler<CreateBomCommand, Result<BomDto>>
{
    public async Task<Result<BomDto>> Handle(CreateBomCommand request, CancellationToken ct)
    {
        var created = Bom.Create(tenantContext.TenantId, request.Code, request.ProductStockItemId, request.ProductLabel);
        if (created.IsFailure) return created.Error;

        var bom = created.Value;
        foreach (var l in request.Lines)
        {
            var addRes = bom.AddComponent(l.ComponentStockItemId, l.ComponentLabel, l.QtyRequired);
            if (addRes.IsFailure) return addRes.Error;
        }

        db.Boms.Add(bom);
        await db.SaveChangesAsync(ct);
        return new BomDto(bom.Id, bom.Code, bom.ProductStockItemId, bom.ProductLabel, bom.Version, bom.IsActive,
            bom.Lines.Select(l => new BomLineDto(l.Id, l.ComponentStockItemId, l.ComponentLabel, l.QtyRequired)).ToList());
    }
}

public sealed record GetBomsQuery : IQuery<IReadOnlyList<BomDto>>;

public sealed class GetBomsHandler(IManufacturingDbContext db)
    : IRequestHandler<GetBomsQuery, Result<IReadOnlyList<BomDto>>>
{
    public async Task<Result<IReadOnlyList<BomDto>>> Handle(GetBomsQuery request, CancellationToken ct)
    {
        var boms = await db.Boms.AsNoTracking().Include(b => b.Lines).OrderBy(b => b.Code).ToListAsync(ct);
        return boms.Select(b => new BomDto(b.Id, b.Code, b.ProductStockItemId, b.ProductLabel, b.Version, b.IsActive,
            b.Lines.Select(l => new BomLineDto(l.Id, l.ComponentStockItemId, l.ComponentLabel, l.QtyRequired)).ToList())).ToList();
    }
}

public sealed record CreateProductionOrderCommand(Guid BomId, Guid WarehouseId, decimal TargetQty) : ICommand<ProductionOrderDto>;

public sealed class CreateProductionOrderHandler(
    IManufacturingDbContext db,
    ITenantContext tenantContext,
    IDateTimeProvider clock) : IRequestHandler<CreateProductionOrderCommand, Result<ProductionOrderDto>>
{
    public async Task<Result<ProductionOrderDto>> Handle(CreateProductionOrderCommand request, CancellationToken ct)
    {
        var bom = await db.Boms.FirstOrDefaultAsync(b => b.Id == request.BomId, ct);
        if (bom is null) return Error.NotFound("manufacturing.bom.not_found", "BOM not found.");

        var count = await db.ProductionOrders.CountAsync(ct);
        var orderNumber = $"MO-{clock.TodayUtc:yyyyMM}-{count + 1:D4}";

        var created = ProductionOrder.Create(tenantContext.TenantId, orderNumber, bom.Id, request.WarehouseId, request.TargetQty);
        if (created.IsFailure) return created.Error;

        var order = created.Value;
        db.ProductionOrders.Add(order);
        await db.SaveChangesAsync(ct);

        return new ProductionOrderDto(order.Id, order.OrderNumber, bom.Id, bom.Code, bom.ProductLabel, order.WarehouseId, order.TargetQty, order.CompletedQty, order.ScrapQty, order.Status);
    }
}

public sealed record ReleaseProductionOrderCommand(Guid ProductionOrderId) : ICommand;

public sealed class ReleaseProductionOrderHandler(
    IManufacturingDbContext db,
    ITenantContext tenantContext,
    IDateTimeProvider clock) : IRequestHandler<ReleaseProductionOrderCommand, Result>
{
    public async Task<Result> Handle(ReleaseProductionOrderCommand request, CancellationToken ct)
    {
        var order = await db.ProductionOrders.FirstOrDefaultAsync(o => o.Id == request.ProductionOrderId, ct);
        if (order is null) return Error.NotFound("manufacturing.order.not_found", "Production order not found.");

        var bom = await db.Boms.FirstOrDefaultAsync(b => b.Id == order.BomId, ct);
        var res = order.Release(clock.UtcNow);
        if (res.IsFailure) return res;

        db.StageIntegrationEvent(new ProductionOrderReleased(tenantContext.TenantId, order.Id, order.OrderNumber, bom?.ProductStockItemId ?? Guid.Empty, order.TargetQty));
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record CompleteProductionOrderCommand(
    Guid ProductionOrderId,
    decimal CompletedQty,
    decimal ScrapQty = 0m,
    IReadOnlyCollection<string>? SerialNumbers = null,
    bool BackflushComponents = true) : ICommand;

public sealed class CompleteProductionOrderHandler(
    IManufacturingDbContext db,
    IInventoryStockContract inventory,
    ITenantContext tenantContext,
    IDateTimeProvider clock) : IRequestHandler<CompleteProductionOrderCommand, Result>
{
    public async Task<Result> Handle(CompleteProductionOrderCommand request, CancellationToken ct)
    {
        var order = await db.ProductionOrders.FirstOrDefaultAsync(o => o.Id == request.ProductionOrderId, ct);
        if (order is null) return Error.NotFound("manufacturing.order.not_found", "Production order not found.");

        var bom = await db.Boms.Include(b => b.Lines).FirstOrDefaultAsync(b => b.Id == order.BomId, ct);
        if (bom is null) return Error.NotFound("manufacturing.bom.not_found", "BOM not found.");

        var res = order.Complete(request.CompletedQty, request.ScrapQty, clock.UtcNow);
        if (res.IsFailure) return res;

        if (request.BackflushComponents)
        {
            var totalUnits = request.CompletedQty + request.ScrapQty;
            foreach (var line in bom.Lines)
            {
                if (line.ComponentStockItemId == bom.ProductStockItemId) continue;
                var consumeQty = decimal.Round(line.QtyRequired * totalUnits, 4, MidpointRounding.AwayFromZero);
                if (consumeQty <= 0m) continue;
                var consumeRes = await inventory.ConsumeStockAsync(line.ComponentStockItemId, order.WarehouseId, consumeQty, $"BACKFLUSH:{order.OrderNumber}", ct);
                if (consumeRes.IsFailure) return consumeRes;
            }
        }

        var receiveRes = await inventory.ReceiveStockAsync(bom.ProductStockItemId, order.WarehouseId, order.CompletedQty, order.OrderNumber, request.SerialNumbers, ct);
        if (receiveRes.IsFailure) return receiveRes;

        db.StageIntegrationEvent(new ProductionCompleted(tenantContext.TenantId, order.Id, order.OrderNumber, bom.ProductStockItemId, order.CompletedQty, order.ScrapQty));
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record GetProductionOrdersQuery : IQuery<IReadOnlyList<ProductionOrderDto>>;

public sealed class GetProductionOrdersHandler(IManufacturingDbContext db)
    : IRequestHandler<GetProductionOrdersQuery, Result<IReadOnlyList<ProductionOrderDto>>>
{
    public async Task<Result<IReadOnlyList<ProductionOrderDto>>> Handle(GetProductionOrdersQuery request, CancellationToken ct)
    {
        var orders = await db.ProductionOrders.AsNoTracking().OrderByDescending(o => o.CreatedAt).Take(100).ToListAsync(ct);
        var boms = await db.Boms.AsNoTracking().ToDictionaryAsync(b => b.Id, b => (b.Code, b.ProductLabel), ct);

        return orders.Select(o =>
        {
            boms.TryGetValue(o.BomId, out var bom);
            return new ProductionOrderDto(o.Id, o.OrderNumber, o.BomId, bom.Code ?? string.Empty, bom.ProductLabel ?? string.Empty, o.WarehouseId, o.TargetQty, o.CompletedQty, o.ScrapQty, o.Status);
        }).ToList();
    }
}
