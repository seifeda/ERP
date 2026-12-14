using ERP.Modules.Inventory.Application.Abstractions;
using ERP.Modules.Inventory.Domain.Stock;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Inventory.Application.Stock;

public sealed record StockTransferDto(
    Guid Id,
    string TransferNumber,
    Guid StockItemId,
    string Sku,
    string ItemName,
    Guid FromWarehouseId,
    string FromWarehouseCode,
    Guid ToWarehouseId,
    string ToWarehouseCode,
    decimal Quantity,
    StockTransferStatus Status,
    DateTimeOffset DispatchedAt,
    DateTimeOffset? ReceivedAt);

public sealed record InventoryValuationDto(
    Guid StockItemId,
    string Sku,
    string Name,
    decimal OnHandQuantity,
    decimal WeightedAvgUnitCost,
    decimal TotalValue,
    string Currency);

public sealed record CreateStockTransferCommand(
    Guid StockItemId,
    Guid FromWarehouseId,
    Guid ToWarehouseId,
    decimal Quantity) : ICommand<StockTransferDto>;

public sealed class CreateStockTransferValidator : AbstractValidator<CreateStockTransferCommand>
{
    public CreateStockTransferValidator()
    {
        RuleFor(x => x.StockItemId).NotEmpty();
        RuleFor(x => x.FromWarehouseId).NotEmpty();
        RuleFor(x => x.ToWarehouseId).NotEmpty().NotEqual(x => x.FromWarehouseId);
        RuleFor(x => x.Quantity).GreaterThan(0m);
    }
}

public sealed class CreateStockTransferHandler(
    IInventoryDbContext db,
    ISender sender,
    ITenantContext tenantContext,
    IDateTimeProvider clock) : IRequestHandler<CreateStockTransferCommand, Result<StockTransferDto>>
{
    public async Task<Result<StockTransferDto>> Handle(CreateStockTransferCommand request, CancellationToken ct)
    {
        var item = await db.StockItems.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.StockItemId, ct);
        if (item is null) return Error.NotFound("inventory.item.not_found", "Stock item was not found.");
        var fromWh = await db.Warehouses.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.FromWarehouseId, ct);
        var toWh = await db.Warehouses.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.ToWarehouseId, ct);
        if (fromWh is null || toWh is null) return Error.NotFound("inventory.warehouse.not_found", "Warehouse was not found.");

        var count = await db.StockTransfers.CountAsync(ct);
        var number = $"TR-{clock.TodayUtc:yyyyMM}-{count + 1:D4}";

        var deduct = await sender.Send(new AdjustStockCommand(request.StockItemId, request.FromWarehouseId, -request.Quantity, $"TRANSFER-OUT:{number}"), ct);
        if (deduct.IsFailure) return deduct.Error;

        var created = StockTransfer.Create(tenantContext.TenantId, number, request.StockItemId, request.FromWarehouseId, request.ToWarehouseId, request.Quantity, clock.UtcNow);
        if (created.IsFailure) return created.Error;

        db.StockTransfers.Add(created.Value);
        await db.SaveChangesAsync(ct);

        var t = created.Value;
        return new StockTransferDto(t.Id, t.TransferNumber, t.StockItemId, item.Sku, item.Name,
            t.FromWarehouseId, fromWh.Code, t.ToWarehouseId, toWh.Code, t.Quantity, t.Status, t.DispatchedAt, t.ReceivedAt);
    }
}

public sealed record ReceiveStockTransferCommand(Guid TransferId) : ICommand;

public sealed class ReceiveStockTransferHandler(
    IInventoryDbContext db,
    ISender sender,
    IDateTimeProvider clock) : IRequestHandler<ReceiveStockTransferCommand, Result>
{
    public async Task<Result> Handle(ReceiveStockTransferCommand request, CancellationToken ct)
    {
        var transfer = await db.StockTransfers.FirstOrDefaultAsync(x => x.Id == request.TransferId, ct);
        if (transfer is null) return Error.NotFound("inventory.transfer.not_found", "Stock transfer was not found.");

        var mark = transfer.MarkReceived(clock.UtcNow);
        if (mark.IsFailure) return mark;

        var receive = await sender.Send(new AdjustStockCommand(transfer.StockItemId, transfer.ToWarehouseId, transfer.Quantity, $"TRANSFER-IN:{transfer.TransferNumber}"), ct);
        if (receive.IsFailure) return receive;

        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record GetStockTransfersQuery : IQuery<IReadOnlyList<StockTransferDto>>;

public sealed class GetStockTransfersHandler(IInventoryDbContext db)
    : IRequestHandler<GetStockTransfersQuery, Result<IReadOnlyList<StockTransferDto>>>
{
    public async Task<Result<IReadOnlyList<StockTransferDto>>> Handle(GetStockTransfersQuery request, CancellationToken ct)
    {
        var transfers = await db.StockTransfers.AsNoTracking().OrderByDescending(x => x.DispatchedAt).Take(100).ToListAsync(ct);
        var items = await db.StockItems.AsNoTracking().ToDictionaryAsync(x => x.Id, ct);
        var warehouses = await db.Warehouses.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Code, ct);

        return transfers.Select(t =>
        {
            items.TryGetValue(t.StockItemId, out var item);
            return new StockTransferDto(t.Id, t.TransferNumber, t.StockItemId, item?.Sku ?? string.Empty, item?.Name ?? string.Empty,
                t.FromWarehouseId, warehouses.GetValueOrDefault(t.FromWarehouseId, string.Empty),
                t.ToWarehouseId, warehouses.GetValueOrDefault(t.ToWarehouseId, string.Empty),
                t.Quantity, t.Status, t.DispatchedAt, t.ReceivedAt);
        }).ToList();
    }
}

public sealed record RecordItemCostCommand(Guid StockItemId, decimal IncomingQuantity, decimal IncomingUnitCost, string Currency = "USD") : ICommand<InventoryValuationDto>;

public sealed class RecordItemCostHandler(IInventoryDbContext db, ITenantContext tenantContext)
    : IRequestHandler<RecordItemCostCommand, Result<InventoryValuationDto>>
{
    public async Task<Result<InventoryValuationDto>> Handle(RecordItemCostCommand request, CancellationToken ct)
    {
        var item = await db.StockItems.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.StockItemId, ct);
        if (item is null) return Error.NotFound("inventory.item.not_found", "Stock item was not found.");
        if (request.IncomingQuantity <= 0m || request.IncomingUnitCost < 0m)
            return Error.Validation("inventory.valuation.invalid", "Quantity must be positive and unit cost non-negative.");

        var val = await db.ItemValuations.FirstOrDefaultAsync(x => x.StockItemId == request.StockItemId, ct);
        if (val is null)
        {
            val = ItemValuation.Create(tenantContext.TenantId, request.StockItemId, request.IncomingUnitCost, request.IncomingQuantity, request.Currency);
            db.ItemValuations.Add(val);
        }
        else
        {
            val.ApplyReceiptCost(request.IncomingQuantity, request.IncomingUnitCost);
        }

        await db.SaveChangesAsync(ct);

        var onHand = await db.StockBalances.AsNoTracking().Where(b => b.StockItemId == request.StockItemId).SumAsync(b => b.QtyOnHand, ct);
        return new InventoryValuationDto(item.Id, item.Sku, item.Name, onHand, val.WeightedAvgUnitCost,
            decimal.Round(onHand * val.WeightedAvgUnitCost, 2, MidpointRounding.AwayFromZero), val.Currency);
    }
}

public sealed record GetInventoryValuationQuery : IQuery<IReadOnlyList<InventoryValuationDto>>;

public sealed class GetInventoryValuationHandler(IInventoryDbContext db)
    : IRequestHandler<GetInventoryValuationQuery, Result<IReadOnlyList<InventoryValuationDto>>>
{
    public async Task<Result<IReadOnlyList<InventoryValuationDto>>> Handle(GetInventoryValuationQuery request, CancellationToken ct)
    {
        var items = await db.StockItems.AsNoTracking().OrderBy(x => x.Sku).ToListAsync(ct);
        var balances = await db.StockBalances.AsNoTracking()
            .GroupBy(b => b.StockItemId)
            .Select(g => new { StockItemId = g.Key, Qty = g.Sum(x => x.QtyOnHand) })
            .ToDictionaryAsync(x => x.StockItemId, x => x.Qty, ct);
        var valuations = await db.ItemValuations.AsNoTracking().ToDictionaryAsync(x => x.StockItemId, ct);

        return items.Select(item =>
        {
            var onHand = balances.GetValueOrDefault(item.Id);
            valuations.TryGetValue(item.Id, out var v);
            var cost = v?.WeightedAvgUnitCost ?? 0m;
            return new InventoryValuationDto(item.Id, item.Sku, item.Name, onHand, cost,
                decimal.Round(onHand * cost, 2, MidpointRounding.AwayFromZero), v?.Currency ?? "USD");
        }).ToList();
    }
}
