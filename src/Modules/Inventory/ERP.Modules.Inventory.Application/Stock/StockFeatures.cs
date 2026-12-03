using ERP.Modules.Inventory.Application.Abstractions;
using ERP.Modules.Inventory.Contracts.Events;
using ERP.Modules.Inventory.Domain.Stock;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Inventory.Application.Stock;

public sealed record StockItemDto(
    Guid Id,
    string Sku,
    string Name,
    string Uom,
    decimal ReorderPoint,
    decimal TotalOnHand,
    decimal TotalReserved,
    decimal TotalAvailable,
    bool IsLowStock);

public sealed record StockMovementDto(
    Guid Id,
    MovementType Type,
    string Sku,
    string ItemName,
    string? FromWarehouse,
    string? ToWarehouse,
    decimal Quantity,
    string? LotNumber,
    string Reference,
    DateTimeOffset MovedAt);

public sealed record CreateStockItemCommand(
    string Sku,
    string Name,
    string Uom = "EA",
    decimal ReorderPoint = 0m) : ICommand<StockItemDto>;

public sealed class CreateStockItemValidator : AbstractValidator<CreateStockItemCommand>
{
    public CreateStockItemValidator()
    {
        RuleFor(x => x.Sku).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Uom).NotEmpty().MaximumLength(16);
        RuleFor(x => x.ReorderPoint).GreaterThanOrEqualTo(0);
    }
}

public sealed class CreateStockItemHandler(
    IInventoryDbContext db,
    ITenantContext tenantContext) : IRequestHandler<CreateStockItemCommand, Result<StockItemDto>>
{
    public async Task<Result<StockItemDto>> Handle(CreateStockItemCommand request, CancellationToken ct)
    {
        var sku = request.Sku.Trim().ToUpperInvariant();
        if (await db.StockItems.AnyAsync(i => i.Sku == sku, ct))
        {
            return Error.Conflict("inventory.item.duplicate_sku", $"SKU '{sku}' already exists.");
        }

        var created = StockItem.Create(tenantContext.TenantId, sku, request.Name, request.Uom, request.ReorderPoint);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var item = created.Value;
        db.StockItems.Add(item);
        await db.SaveChangesAsync(ct);

        return new StockItemDto(item.Id, item.Sku, item.Name, item.Uom, item.ReorderPoint, 0m, 0m, 0m, false);
    }
}

public sealed record AdjustStockCommand(
    Guid StockItemId,
    Guid WarehouseId,
    decimal QuantityDelta,
    string Reference,
    string BinCode = "DEFAULT",
    string? LotNumber = null) : ICommand;

public sealed class AdjustStockValidator : AbstractValidator<AdjustStockCommand>
{
    public AdjustStockValidator()
    {
        RuleFor(x => x.StockItemId).NotEmpty();
        RuleFor(x => x.WarehouseId).NotEmpty();
        RuleFor(x => x.QuantityDelta).NotEqual(0m);
        RuleFor(x => x.Reference).NotEmpty().MaximumLength(120);
    }
}

public sealed class AdjustStockHandler(
    IInventoryDbContext db,
    ITenantContext tenantContext,
    IDateTimeProvider clock) : IRequestHandler<AdjustStockCommand, Result>
{
    public async Task<Result> Handle(AdjustStockCommand request, CancellationToken ct)
    {
        var item = await db.StockItems.FirstOrDefaultAsync(i => i.Id == request.StockItemId, ct);
        if (item is null)
        {
            return Error.NotFound("inventory.item.not_found", "Stock item was not found.");
        }

        var whExists = await db.Warehouses.AnyAsync(w => w.Id == request.WarehouseId, ct);
        if (!whExists)
        {
            return Error.NotFound("inventory.warehouse.not_found", "Warehouse was not found.");
        }

        var bin = string.IsNullOrWhiteSpace(request.BinCode) ? "DEFAULT" : request.BinCode.Trim().ToUpperInvariant();
        var lot = request.LotNumber?.Trim().ToUpperInvariant();

        var balance = await db.StockBalances.FirstOrDefaultAsync(
            b => b.StockItemId == item.Id && b.WarehouseId == request.WarehouseId && b.BinCode == bin && b.LotNumber == lot,
            ct);

        if (balance is null)
        {
            balance = StockBalance.Create(tenantContext.TenantId, item.Id, request.WarehouseId, bin, lot);
            db.StockBalances.Add(balance);
        }

        var adjustRes = balance.Adjust(request.QuantityDelta);
        if (adjustRes.IsFailure)
        {
            return adjustRes;
        }

        var moveType = request.QuantityDelta > 0 ? MovementType.Receipt : MovementType.Adjustment;
        db.StockMovements.Add(StockMovement.Record(
            tenantContext.TenantId,
            moveType,
            item.Id,
            request.QuantityDelta < 0 ? request.WarehouseId : null,
            request.QuantityDelta > 0 ? request.WarehouseId : null,
            Math.Abs(request.QuantityDelta),
            request.Reference,
            clock.UtcNow,
            lot));

        db.StageIntegrationEvent(new InventoryAdjusted(
            tenantContext.TenantId,
            item.Id,
            request.WarehouseId,
            request.QuantityDelta,
            request.Reference));

        if (item.ReorderPoint > 0m && balance.QtyAvailable <= item.ReorderPoint)
        {
            db.StageIntegrationEvent(new StockLevelLow(
                tenantContext.TenantId,
                item.Id,
                item.Sku,
                balance.QtyAvailable,
                item.ReorderPoint));
        }

        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record GetStockOverviewQuery(string? Search = null) : IQuery<IReadOnlyList<StockItemDto>>;

public sealed class GetStockOverviewHandler(IInventoryDbContext db)
    : IRequestHandler<GetStockOverviewQuery, Result<IReadOnlyList<StockItemDto>>>
{
    public async Task<Result<IReadOnlyList<StockItemDto>>> Handle(GetStockOverviewQuery request, CancellationToken ct)
    {
        var itemsQuery = db.StockItems.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            itemsQuery = itemsQuery.Where(i =>
                i.Sku.Contains(term, StringComparison.OrdinalIgnoreCase)
                || i.Name.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        var items = await itemsQuery.OrderBy(i => i.Sku).ToListAsync(ct);
        var balances = await db.StockBalances.AsNoTracking().ToListAsync(ct);
        var byItem = balances.GroupBy(b => b.StockItemId).ToDictionary(g => g.Key, g => g.ToList());

        return items.Select(i =>
        {
            var list = byItem.GetValueOrDefault(i.Id, []);
            var onHand = list.Sum(b => b.QtyOnHand);
            var reserved = list.Sum(b => b.QtyReserved);
            var avail = onHand - reserved;
            return new StockItemDto(i.Id, i.Sku, i.Name, i.Uom, i.ReorderPoint, onHand, reserved, avail, i.ReorderPoint > 0m && avail <= i.ReorderPoint);
        }).ToList();
    }
}

public sealed record GetStockMovementsQuery : IQuery<IReadOnlyList<StockMovementDto>>;

public sealed class GetStockMovementsHandler(IInventoryDbContext db)
    : IRequestHandler<GetStockMovementsQuery, Result<IReadOnlyList<StockMovementDto>>>
{
    public async Task<Result<IReadOnlyList<StockMovementDto>>> Handle(GetStockMovementsQuery request, CancellationToken ct)
    {
        var moves = await db.StockMovements
            .AsNoTracking()
            .OrderByDescending(m => m.MovedAt)
            .Take(100)
            .ToListAsync(ct);

        var items = await db.StockItems.AsNoTracking().ToDictionaryAsync(i => i.Id, i => (i.Sku, i.Name), ct);
        var whs = await db.Warehouses.AsNoTracking().ToDictionaryAsync(w => w.Id, w => w.Code, ct);

        return moves.Select(m =>
        {
            items.TryGetValue(m.StockItemId, out var item);
            return new StockMovementDto(
                m.Id,
                m.Type,
                item.Sku ?? string.Empty,
                item.Name ?? string.Empty,
                m.FromWarehouseId.HasValue ? whs.GetValueOrDefault(m.FromWarehouseId.Value) : null,
                m.ToWarehouseId.HasValue ? whs.GetValueOrDefault(m.ToWarehouseId.Value) : null,
                m.Quantity,
                m.LotNumber,
                m.Reference,
                m.MovedAt);
        }).ToList();
    }
}
