using ERP.Modules.Inventory.Application.Abstractions;
using ERP.Modules.Inventory.Contracts.Events;
using ERP.Modules.Inventory.Domain.Stock;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Inventory.Application.Stock;

public sealed record PickWaveSummaryDto(Guid Id, string Number, string Reference, Guid WarehouseId, string WarehouseCode, PickWaveStatus Status, DateTimeOffset CreatedAt, int LineCount, int PickedLineCount);
public sealed record PickWaveLineDto(Guid Id, Guid StockItemId, string Sku, string ItemName, string BinCode, string? LotNumber, DateOnly? ExpirationDate, decimal SuggestedQuantity, decimal? PickedQuantity, bool IsSerialTracked, IReadOnlyList<string> SuggestedSerialNumbers, IReadOnlyList<string> PickedSerialNumbers);
public sealed record PickWaveDetailsDto(PickWaveSummaryDto Summary, IReadOnlyList<PickWaveLineDto> Lines);

public sealed record CreatePickWaveCommand(Guid WarehouseId, Guid StockItemId, decimal Quantity, string Reference) : ICommand<PickWaveDetailsDto>;
public sealed class CreatePickWaveValidator : AbstractValidator<CreatePickWaveCommand>
{
    public CreatePickWaveValidator()
    {
        RuleFor(x => x.WarehouseId).NotEmpty();
        RuleFor(x => x.StockItemId).NotEmpty();
        RuleFor(x => x.Quantity).GreaterThan(0).LessThanOrEqualTo(1000000);
        RuleFor(x => x.Reference).NotEmpty().MaximumLength(120);
    }
}

public sealed class CreatePickWaveHandler(IInventoryDbContext db, ITenantContext tenant, IDateTimeProvider clock)
    : IRequestHandler<CreatePickWaveCommand, Result<PickWaveDetailsDto>>
{
    public async Task<Result<PickWaveDetailsDto>> Handle(CreatePickWaveCommand request, CancellationToken ct)
    {
        if (!await db.Warehouses.AnyAsync(x => x.Id == request.WarehouseId, ct)) return Error.NotFound("inventory.warehouse.not_found", "Warehouse was not found.");
        var item = await db.StockItems.FirstOrDefaultAsync(x => x.Id == request.StockItemId && x.IsActive, ct);
        if (item is null) return Error.NotFound("inventory.item.not_found", "Active stock item was not found.");
        if (item.IsSerialTracked && request.Quantity != decimal.Truncate(request.Quantity))
            return Error.Validation("inventory.pick_wave.serial_whole_units", "Serial-tracked items must be picked in whole units.");

        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var balances = await db.StockBalances.Where(x => x.StockItemId == item.Id && x.WarehouseId == request.WarehouseId
                && x.QtyAvailable > 0 && (x.ExpirationDate == null || x.ExpirationDate >= today))
            .OrderBy(x => x.ExpirationDate == null).ThenBy(x => x.ExpirationDate).ThenBy(x => x.BinCode).ThenBy(x => x.LotNumber)
            .ToListAsync(ct);
        if (balances.Sum(x => x.QtyAvailable) < request.Quantity)
            return Error.Conflict("inventory.pick_wave.insufficient", "Available non-expired stock is insufficient for this pick request.");

        var count = await db.PickWaves.CountAsync(ct);
        var wave = PickWave.Create(tenant.TenantId, $"PW-{clock.TodayUtc:yyyyMM}-{count + 1:D4}", request.Reference, request.WarehouseId);
        db.PickWaves.Add(wave);
        var remaining = request.Quantity;
        foreach (var balance in balances)
        {
            if (remaining <= 0) break;
            var quantity = Math.Min(balance.QtyAvailable, remaining);
            IReadOnlyList<string>? suggestedSerials = null;
            if (item.IsSerialTracked)
            {
                var serials = await db.StockSerials.Where(x => x.StockItemId == item.Id && x.WarehouseId == request.WarehouseId
                        && x.BinCode == balance.BinCode && x.LotNumber == balance.LotNumber && x.Status == StockSerialStatus.Available)
                    .OrderBy(x => x.SerialNumber).Take((int)quantity).ToListAsync(ct);
                if (serials.Count != (int)quantity)
                    return Error.Conflict("inventory.pick_wave.serial_balance_mismatch", $"Serialized stock records do not match the available balance for bin {balance.BinCode}.");
                suggestedSerials = serials.Select(x => x.SerialNumber).ToArray();
            }
            db.PickWaveLines.Add(PickWaveLine.Create(tenant.TenantId, wave.Id, balance, quantity, suggestedSerials));
            remaining -= quantity;
        }
        await db.SaveChangesAsync(ct);
        return await PickWaveQueries.GetDetailsAsync(db, wave.Id, ct);
    }
}

public sealed record CreateReservationPickWaveCommand(string Reference, Guid WarehouseId) : ICommand;
public sealed class CreateReservationPickWaveValidator : AbstractValidator<CreateReservationPickWaveCommand>
{
    public CreateReservationPickWaveValidator()
    {
        RuleFor(x => x.Reference).NotEmpty().MaximumLength(120);
        RuleFor(x => x.WarehouseId).NotEmpty();
    }
}

public sealed class CreateReservationPickWaveHandler(IInventoryDbContext db, ITenantContext tenant, IDateTimeProvider clock)
    : IRequestHandler<CreateReservationPickWaveCommand, Result>
{
    public async Task<Result> Handle(CreateReservationPickWaveCommand request, CancellationToken ct)
    {
        if (await db.PickWaves.AnyAsync(x => x.Reference == request.Reference && x.WarehouseId == request.WarehouseId && x.IsReservationPick, ct))
            return Result.Success();
        var reservations = await db.StockReservations.Where(x => x.Reference == request.Reference && x.WarehouseId == request.WarehouseId
            && x.Status == StockReservationStatus.Active).OrderBy(x => x.StockItemId).ThenBy(x => x.StockBalanceId).ToListAsync(ct);
        if (reservations.Count == 0) return Error.Conflict("inventory.pick_wave.reservations_missing", "No active stock reservations were found for this order.");

        var itemIds = reservations.Select(x => x.StockItemId).Distinct().ToArray();
        var items = await db.StockItems.Where(x => itemIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var balanceIds = reservations.Select(x => x.StockBalanceId).Distinct().ToArray();
        var balances = await db.StockBalances.Where(x => balanceIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        foreach (var reservation in reservations)
        {
            if (!balances.TryGetValue(reservation.StockBalanceId, out var balance) || balance.QtyReserved < reservation.Quantity)
                return Error.Conflict("inventory.pick_wave.reservation_mismatch", "Reserved quantity no longer matches its stock balance.");
            if (!items.TryGetValue(reservation.StockItemId, out var item)) return Error.NotFound("inventory.item.not_found", "A reserved stock item was not found.");
            if (item.IsSerialTracked && reservation.GetSerialNumbers().Count != reservation.Quantity)
                return Error.Conflict("inventory.pick_wave.reservation_serial_mismatch", "Reserved serials do not match the reserved quantity.");
        }

        var count = await db.PickWaves.CountAsync(ct);
        var wave = PickWave.Create(tenant.TenantId, $"PW-{clock.TodayUtc:yyyyMM}-{count + 1:D4}", request.Reference, request.WarehouseId, isReservationPick: true);
        db.PickWaves.Add(wave);
        foreach (var reservation in reservations)
            db.PickWaveLines.Add(PickWaveLine.Create(tenant.TenantId, wave.Id, balances[reservation.StockBalanceId], reservation.Quantity,
                reservation.GetSerialNumbers(), reservation.Id));
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record GetPickWavesQuery : IQuery<IReadOnlyList<PickWaveSummaryDto>>;
public sealed class GetPickWavesHandler(IInventoryDbContext db) : IRequestHandler<GetPickWavesQuery, Result<IReadOnlyList<PickWaveSummaryDto>>>
{
    public async Task<Result<IReadOnlyList<PickWaveSummaryDto>>> Handle(GetPickWavesQuery request, CancellationToken ct)
    {
        var waves = await db.PickWaves.AsNoTracking().OrderByDescending(x => x.CreatedAt).Take(100).ToListAsync(ct);
        var ids = waves.Select(x => x.Id).ToArray();
        var lines = await db.PickWaveLines.AsNoTracking().Where(x => ids.Contains(x.PickWaveId)).ToListAsync(ct);
        var warehouses = await db.Warehouses.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Code, ct);
        var grouped = lines.GroupBy(x => x.PickWaveId).ToDictionary(x => x.Key, x => x.ToList());
        return waves.Select(x =>
        {
            var rows = grouped.GetValueOrDefault(x.Id, []);
            return new PickWaveSummaryDto(x.Id, x.Number, x.Reference, x.WarehouseId, warehouses.GetValueOrDefault(x.WarehouseId, string.Empty), x.Status, x.CreatedAt, rows.Count, rows.Count(y => y.PickedQuantity is not null));
        }).ToList();
    }
}

public sealed record GetPickWaveDetailsQuery(Guid WaveId) : IQuery<PickWaveDetailsDto>;
public sealed class GetPickWaveDetailsHandler(IInventoryDbContext db) : IRequestHandler<GetPickWaveDetailsQuery, Result<PickWaveDetailsDto>>
{
    public Task<Result<PickWaveDetailsDto>> Handle(GetPickWaveDetailsQuery request, CancellationToken ct) => PickWaveQueries.GetDetailsAsync(db, request.WaveId, ct);
}

internal static class PickWaveQueries
{
    internal static async Task<Result<PickWaveDetailsDto>> GetDetailsAsync(IInventoryDbContext db, Guid id, CancellationToken ct)
    {
        var wave = await db.PickWaves.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (wave is null) return Error.NotFound("inventory.pick_wave.not_found", "Pick wave was not found.");
        var lines = await db.PickWaveLines.AsNoTracking().Where(x => x.PickWaveId == id).OrderBy(x => x.BinCode).ThenBy(x => x.LotNumber).ToListAsync(ct);
        var itemIds = lines.Select(x => x.StockItemId).Distinct().ToArray();
        var items = await db.StockItems.AsNoTracking().Where(x => itemIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => (x.Sku, x.Name, x.IsSerialTracked), ct);
        var warehouseCode = await db.Warehouses.AsNoTracking().Where(x => x.Id == wave.WarehouseId).Select(x => x.Code).FirstOrDefaultAsync(ct) ?? string.Empty;
        var detailLines = lines.Select(line =>
        {
            items.TryGetValue(line.StockItemId, out var item);
            return new PickWaveLineDto(line.Id, line.StockItemId, item.Sku ?? string.Empty, item.Name ?? string.Empty, line.BinCode, line.LotNumber,
                line.ExpirationDate, line.SuggestedQuantity, line.PickedQuantity, item.IsSerialTracked, line.GetSuggestedSerials(), line.GetPickedSerials());
        }).ToList();
        var summary = new PickWaveSummaryDto(wave.Id, wave.Number, wave.Reference, wave.WarehouseId, warehouseCode, wave.Status, wave.CreatedAt,
            detailLines.Count, detailLines.Count(x => x.PickedQuantity is not null));
        return new PickWaveDetailsDto(summary, detailLines);
    }
}

public sealed record RecordPickLineCommand(Guid LineId, decimal? PickedQuantity = null, IReadOnlyCollection<string>? SerialNumbers = null) : ICommand;
public sealed class RecordPickLineValidator : AbstractValidator<RecordPickLineCommand>
{
    public RecordPickLineValidator()
    {
        RuleFor(x => x.LineId).NotEmpty();
        RuleFor(x => x.PickedQuantity).GreaterThanOrEqualTo(0).When(x => x.PickedQuantity.HasValue);
        RuleFor(x => x.SerialNumbers).Must(x => x is null || (x.Count <= 5000 && x.All(s => !string.IsNullOrWhiteSpace(s) && s.Trim().Length <= 100)))
            .WithMessage("Enter at most 5,000 serial numbers, each no longer than 100 characters.");
        RuleFor(x => x).Must(x => (x.PickedQuantity is null) != (x.SerialNumbers is null)).WithMessage("Provide either a picked quantity or a serial scan list.");
    }
}

public sealed class RecordPickLineHandler(IInventoryDbContext db) : IRequestHandler<RecordPickLineCommand, Result>
{
    public async Task<Result> Handle(RecordPickLineCommand request, CancellationToken ct)
    {
        var line = await db.PickWaveLines.FirstOrDefaultAsync(x => x.Id == request.LineId, ct);
        if (line is null) return Error.NotFound("inventory.pick_wave.line_not_found", "Pick line was not found.");
        var wave = await db.PickWaves.FirstOrDefaultAsync(x => x.Id == line.PickWaveId, ct);
        if (wave is null) return Error.NotFound("inventory.pick_wave.not_found", "Pick wave was not found.");
        if (wave.Status != PickWaveStatus.Open) return Error.Conflict("inventory.pick_wave.not_open", "A posted pick wave cannot be changed.");
        var item = await db.StockItems.FirstOrDefaultAsync(x => x.Id == line.StockItemId, ct);
        if (item is null) return Error.NotFound("inventory.item.not_found", "Stock item was not found.");
        if (item.IsSerialTracked && request.SerialNumbers is null)
            return Error.Validation("inventory.pick_wave.serial_scan_required", "Scan every serial unit picked from this bin.");
        if (!item.IsSerialTracked && (request.SerialNumbers is not null || request.PickedQuantity is null))
            return Error.Validation("inventory.pick_wave.quantity_required", "Enter a picked quantity for this item.");
        var result = item.IsSerialTracked ? line.RecordSerials(request.SerialNumbers!) : line.RecordQuantity(request.PickedQuantity!.Value);
        if (result.IsFailure) return result;
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record PostPickWaveCommand(Guid WaveId) : ICommand;
public sealed class PostPickWaveHandler(IInventoryDbContext db, ITenantContext tenant, IDateTimeProvider clock, IDistributedLockProvider locks)
    : IRequestHandler<PostPickWaveCommand, Result>
{
    public async Task<Result> Handle(PostPickWaveCommand request, CancellationToken ct)
    {
        await using var lease = await locks.TryAcquireAsync($"inventory:{tenant.TenantId}:pick-wave:{request.WaveId}", TimeSpan.FromSeconds(15), ct);
        if (lease is null) return Error.Conflict("inventory.pick_wave.busy", "This pick wave is already being posted.");
        var wave = await db.PickWaves.FirstOrDefaultAsync(x => x.Id == request.WaveId, ct);
        if (wave is null) return Error.NotFound("inventory.pick_wave.not_found", "Pick wave was not found.");
        if (wave.Status != PickWaveStatus.Open) return Error.Conflict("inventory.pick_wave.not_open", "Pick wave is already posted.");
        var lines = await db.PickWaveLines.Where(x => x.PickWaveId == wave.Id).ToListAsync(ct);
        if (lines.Count == 0 || lines.Any(x => x.PickedQuantity is null))
            return Error.Conflict("inventory.pick_wave.incomplete", "Record a picked quantity or serial scan for every line before posting.");
        var balanceIds = lines.Select(x => x.StockBalanceId).Distinct().ToArray();
        var balances = await db.StockBalances.Where(x => balanceIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var itemIds = lines.Select(x => x.StockItemId).Distinct().ToArray();
        var items = await db.StockItems.Where(x => itemIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var reservationIds = lines.Where(x => x.StockReservationId.HasValue).Select(x => x.StockReservationId!.Value).ToArray();
        var reservations = reservationIds.Length == 0 ? [] : await db.StockReservations.Where(x => reservationIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        if (wave.IsReservationPick && lines.Any(x => !x.StockReservationId.HasValue))
            return Error.Conflict("inventory.pick_wave.reservation_link_missing", "A sales order pick line is missing its reservation link.");
        if (!wave.IsReservationPick && lines.Any(x => x.StockReservationId.HasValue))
            return Error.Conflict("inventory.pick_wave.unexpected_reservation", "A manual pick wave cannot post sales order reservation lines.");
        var serialNumbers = lines.SelectMany(x => x.GetPickedSerials()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var serialRows = serialNumbers.Length == 0 ? [] : await db.StockSerials.Where(x => x.StockItemId != Guid.Empty && serialNumbers.Contains(x.SerialNumber)).ToListAsync(ct);

        foreach (var line in lines)
        {
            if (!balances.TryGetValue(line.StockBalanceId, out var balance)) return Error.Conflict("inventory.pick_wave.balance_missing", "A planned stock balance no longer exists.");
            if (!items.TryGetValue(line.StockItemId, out var item)) return Error.NotFound("inventory.item.not_found", "A stock item in this pick wave was not found.");
            StockReservation? reservation = null;
            if (line.StockReservationId is { } reservationId)
            {
                if (!reservations.TryGetValue(reservationId, out reservation) || reservation.Status != StockReservationStatus.Active)
                    return Error.Conflict("inventory.pick_wave.reservation_inactive", "A linked stock reservation is no longer active.");
                if (reservation.Quantity != line.SuggestedQuantity || line.PickedQuantity != line.SuggestedQuantity)
                    return Error.Conflict("inventory.pick_wave.reservation_incomplete", "Sales order pick waves require the full reserved quantity on every line.");
            }
            if (line.PickedQuantity > 0 && line.ExpirationDate is { } expiry && expiry < DateOnly.FromDateTime(clock.UtcNow.UtcDateTime))
                return Error.Conflict("inventory.pick_wave.expired_lot", $"The lot in bin {line.BinCode} expired after planning. Replan this pick wave.");
            if (line.PickedQuantity!.Value > balance.QtyAvailable + (reservation?.Quantity ?? 0m))
                return Error.Conflict("inventory.pick_wave.stock_changed", $"Available stock in bin {line.BinCode} changed. Replan this pick wave.");
            if (item.IsSerialTracked)
            {
                if (line.PickedSerialNumbers is null) return Error.Conflict("inventory.pick_wave.serial_scan_required", "Scan every serialized picked line before posting.");
                var picked = line.GetPickedSerials();
                if (picked.Count != line.PickedQuantity)
                    return Error.Conflict("inventory.pick_wave.serial_quantity_mismatch", "Picked serial count does not match picked quantity.");
                var expected = line.GetSuggestedSerials().ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (picked.Any(x => !expected.Contains(x))) return Error.Conflict("inventory.pick_wave.serial_unplanned", "A picked serial is outside the suggested bin and lot.");
                var requiredStatus = reservation is null ? StockSerialStatus.Available : StockSerialStatus.Reserved;
                foreach (var number in picked)
                {
                    var serial = serialRows.FirstOrDefault(x => x.SerialNumber == number && x.StockItemId == line.StockItemId);
                    if (serial is null || serial.WarehouseId != wave.WarehouseId || serial.BinCode != line.BinCode || serial.LotNumber != line.LotNumber
                        || serial.Status != requiredStatus || (reservation is not null && serial.ReservationReference != wave.Reference))
                        return Error.Conflict("inventory.pick_wave.serial_unavailable", $"Serial '{number}' is no longer available in the suggested bin.");
                }
            }
        }

        foreach (var line in lines)
        {
            var balance = balances[line.StockBalanceId];
            var pickedQuantity = line.PickedQuantity!.Value;
            if (pickedQuantity <= 0) continue;
            if (items[line.StockItemId].IsSerialTracked)
            {
                foreach (var number in line.GetPickedSerials())
                {
                    var serial = serialRows.First(x => x.StockItemId == line.StockItemId && x.SerialNumber == number);
                    var issue = serial.Issue(wave.Reference, clock.UtcNow);
                    if (issue.IsFailure) return issue;
                }
            }
            if (line.StockReservationId is { } reservationId)
            {
                var reservation = reservations[reservationId];
                var releaseReservation = balance.ReleaseReservation(reservation.Quantity);
                if (releaseReservation.IsFailure) return releaseReservation;
                var completeReservation = reservation.CompletePick(pickedQuantity);
                if (completeReservation.IsFailure) return completeReservation;
            }
            var adjustment = balance.Adjust(-pickedQuantity);
            if (adjustment.IsFailure) return adjustment;
            db.StockMovements.Add(StockMovement.Record(tenant.TenantId, MovementType.Issue, line.StockItemId,
                wave.WarehouseId, null, pickedQuantity, wave.Reference, clock.UtcNow, line.LotNumber, line.ExpirationDate));
            db.StageIntegrationEvent(new InventoryAdjusted(tenant.TenantId, line.StockItemId, wave.WarehouseId, -pickedQuantity, wave.Reference));
        }

        var posted = wave.Post(clock.UtcNow);
        if (posted.IsFailure) return posted;
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}
