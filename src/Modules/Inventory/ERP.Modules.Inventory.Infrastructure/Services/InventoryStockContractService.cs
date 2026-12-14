using ERP.Modules.Inventory.Application.Abstractions;
using ERP.Modules.Inventory.Application.Stock;
using ERP.Modules.Inventory.Contracts;
using ERP.Modules.Inventory.Contracts.Events;
using ERP.Modules.Inventory.Domain.Stock;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Inventory.Infrastructure.Services;

public sealed class InventoryStockContractService(
    ISender sender,
    IInventoryDbContext db,
    ITenantContext tenantContext,
    IDateTimeProvider clock) : IInventoryStockContract
{
    public Task<Result> ReceiveStockAsync(
        Guid stockItemId,
        Guid warehouseId,
        decimal quantity,
        string reference,
        IReadOnlyCollection<string>? serialNumbers = null,
        CancellationToken ct = default)
    {
        if (quantity <= 0m)
        {
            return Task.FromResult(Result.Failure(Error.Validation("inventory.receive.qty_invalid", "Receipt quantity must be positive.")));
        }

        return sender.Send(new AdjustStockCommand(stockItemId, warehouseId, quantity, reference, SerialNumbers: serialNumbers), ct);
    }

    public async Task<Result> ReserveStockAsync(
        Guid stockItemId,
        Guid warehouseId,
        decimal quantity,
        string reference,
        CancellationToken ct = default)
    {
        if (quantity <= 0m)
        {
            return Error.Validation("inventory.reserve.qty_invalid", "Reservation quantity must be positive.");
        }

        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var item = await db.StockItems.FirstOrDefaultAsync(x => x.Id == stockItemId, ct);
        if (item is null) return Error.NotFound("inventory.item.not_found", "Stock item was not found.");
        if (item.IsSerialTracked && quantity != decimal.Truncate(quantity))
            return Error.Validation("inventory.serial.whole_units", "Serial-tracked items can only be reserved in whole units.");
        var balances = await db.StockBalances
            .Where(b => b.StockItemId == stockItemId && b.WarehouseId == warehouseId && b.BinCode == "DEFAULT"
                && b.QtyOnHand - b.QtyReserved > 0 && (b.ExpirationDate == null || b.ExpirationDate >= today))
            .OrderBy(b => b.ExpirationDate == null)
            .ThenBy(b => b.ExpirationDate)
            .ToListAsync(ct);

        if (balances.Count == 0)
        {
            return Error.Conflict("inventory.stock.unavailable", "No stock balance exists in the selected warehouse.");
        }

        if (balances.Sum(b => b.QtyAvailable) < quantity)
        {
            return Error.Conflict("inventory.stock.insufficient", "Available non-expired stock is insufficient for this reservation.");
        }

        if (item.IsSerialTracked && await db.StockSerials.CountAsync(x => x.StockItemId == stockItemId && x.WarehouseId == warehouseId
                && x.Status == StockSerialStatus.Available && x.BinCode == "DEFAULT", ct) < quantity)
            return Error.Conflict("inventory.serial.insufficient", "There are not enough available serial records to cover this reservation.");

        var remaining = quantity;
        foreach (var balance in balances)
        {
            var reserveQty = Math.Min(balance.QtyAvailable, remaining);
            if (reserveQty <= 0) continue;
            IReadOnlyList<string> reservedSerialNumbers = [];
            if (item.IsSerialTracked)
            {
                var serials = await db.StockSerials.Where(x => x.StockItemId == stockItemId && x.WarehouseId == warehouseId
                    && x.BinCode == balance.BinCode && x.LotNumber == balance.LotNumber && x.Status == StockSerialStatus.Available)
                    .OrderBy(x => x.SerialNumber).Take((int)reserveQty).ToListAsync(ct);
                if (serials.Count != (int)reserveQty)
                    return Error.Conflict("inventory.serial.balance_mismatch", "Serial records do not match the available stock balance.");
                reservedSerialNumbers = serials.Select(x => x.SerialNumber).ToArray();
                foreach (var serial in serials)
                {
                    var serialReserveResult = serial.Reserve(reference);
                    if (serialReserveResult.IsFailure) return serialReserveResult;
                }
            }
            var result = balance.Reserve(reserveQty);
            if (result.IsFailure) return result;
            db.StockReservations.Add(StockReservation.Create(tenantContext.TenantId, stockItemId, warehouseId,
                balance.Id, reference, reserveQty, reservedSerialNumbers));
            remaining -= reserveQty;
            if (remaining <= 0) break;
        }

        db.StageIntegrationEvent(new StockReserved(tenantContext.TenantId, stockItemId, warehouseId, quantity, reference));
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public Task<Result> CreateReservationPickWaveAsync(string reference, Guid warehouseId, CancellationToken ct = default) =>
        sender.Send(new CreateReservationPickWaveCommand(reference, warehouseId), ct);

    public async Task<bool> IsReservationPickWavePostedAsync(string reference, Guid warehouseId, CancellationToken ct = default) =>
        await db.PickWaves.AnyAsync(x => x.Reference == reference && x.WarehouseId == warehouseId
            && x.IsReservationPick && x.Status == PickWaveStatus.Posted, ct);

    public async Task<Result> ReleaseReservationsAsync(string reference, Guid warehouseId, CancellationToken ct = default)
    {
        var reservations = await db.StockReservations.Where(x => x.Reference == reference && x.WarehouseId == warehouseId
            && x.Status == StockReservationStatus.Active).ToListAsync(ct);
        if (reservations.Count == 0) return Result.Success();
        var balances = await db.StockBalances.Where(x => reservations.Select(r => r.StockBalanceId).Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var serials = await db.StockSerials.Where(x => x.WarehouseId == warehouseId && x.ReservationReference == reference
            && x.Status == StockSerialStatus.Reserved).ToListAsync(ct);
        foreach (var reservation in reservations)
        {
            if (!balances.TryGetValue(reservation.StockBalanceId, out var balance))
                return Error.Conflict("inventory.reservation.balance_missing", "A reservation balance could not be found.");
            var release = balance.ReleaseReservation(reservation.Quantity);
            if (release.IsFailure) return release;
            var reservationRelease = reservation.Release();
            if (reservationRelease.IsFailure) return reservationRelease;
        }
        foreach (var serial in serials)
        {
            var release = serial.ReleaseReservation(reference);
            if (release.IsFailure) return release;
        }
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public Task<Result> ConsumeStockAsync(
        Guid stockItemId,
        Guid warehouseId,
        decimal quantity,
        string reference,
        CancellationToken ct = default)
    {
        if (quantity <= 0m)
        {
            return Task.FromResult(Result.Failure(Error.Validation("inventory.consume.qty_invalid", "Consumption quantity must be positive.")));
        }

        return sender.Send(new AdjustStockCommand(stockItemId, warehouseId, -quantity, reference), ct);
    }

    public async Task<Result> QuarantineStockAsync(
        Guid stockItemId,
        Guid warehouseId,
        decimal quantity,
        string reference,
        CancellationToken ct = default)
    {
        if (quantity <= 0m)
        {
            return Error.Validation("inventory.quarantine.qty_invalid", "Quarantine quantity must be positive.");
        }

        var deduct = await sender.Send(new AdjustStockCommand(stockItemId, warehouseId, -quantity, $"QUARANTINE-OUT:{reference}", BinCode: "DEFAULT"), ct);
        if (deduct.IsFailure) return deduct;

        return await sender.Send(new AdjustStockCommand(stockItemId, warehouseId, quantity, $"QUARANTINE-IN:{reference}", BinCode: "QUARANTINE"), ct);
    }

    public async Task<decimal> GetOnHandQuantityAsync(
        Guid stockItemId,
        Guid? warehouseId = null,
        CancellationToken ct = default)
    {
        var query = db.StockBalances.AsNoTracking()
            .Where(b => b.StockItemId == stockItemId && b.BinCode != "QUARANTINE");

        if (warehouseId.HasValue)
        {
            query = query.Where(b => b.WarehouseId == warehouseId.Value);
        }

        return await query.SumAsync(b => b.QtyOnHand, ct);
    }
}
