using ERP.Modules.Inventory.Application.Abstractions;
using ERP.Modules.Inventory.Contracts.Events;
using ERP.Modules.Inventory.Domain.Stock;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Inventory.Application.Stock;

public sealed record CycleCountSummaryDto(Guid Id, string Number, Guid WarehouseId, string WarehouseCode, CycleCountStatus Status, DateTimeOffset StartedAt, int LineCount, int CountedLineCount, decimal VarianceQuantity);
public sealed record CycleCountLineDto(Guid Id, Guid StockBalanceId, Guid StockItemId, string Sku, string ItemName, string BinCode, string? LotNumber, DateOnly? ExpirationDate, decimal ExpectedQuantity, decimal? CountedQuantity, decimal? VarianceQuantity, bool IsSerialTracked, IReadOnlyList<string> ExpectedSerialNumbers, IReadOnlyList<string> CountedSerialNumbers);
public sealed record CycleCountDetailsDto(CycleCountSummaryDto Summary, IReadOnlyList<CycleCountLineDto> Lines);

public sealed record CreateCycleCountCommand(Guid WarehouseId) : ICommand<CycleCountSummaryDto>;
public sealed class CreateCycleCountHandler(IInventoryDbContext db, ITenantContext tenant, IDateTimeProvider clock)
    : IRequestHandler<CreateCycleCountCommand, Result<CycleCountSummaryDto>>
{
    public async Task<Result<CycleCountSummaryDto>> Handle(CreateCycleCountCommand request, CancellationToken ct)
    {
        if (!await db.Warehouses.AnyAsync(x => x.Id == request.WarehouseId, ct)) return Error.NotFound("inventory.warehouse.not_found", "Warehouse was not found.");
        if (await db.CycleCounts.AnyAsync(x => x.WarehouseId == request.WarehouseId && x.Status == CycleCountStatus.Open, ct))
            return Error.Conflict("inventory.cycle_count.open_exists", "This warehouse already has an open cycle count.");

        var balances = await db.StockBalances.Where(x => x.WarehouseId == request.WarehouseId && (x.QtyOnHand != 0 || x.QtyReserved != 0)).ToListAsync(ct);
        var trackedItemIds = balances.Select(x => x.StockItemId).Distinct().ToArray();
        var trackedIds = await db.StockItems.Where(x => trackedItemIds.Contains(x.Id) && x.IsSerialTracked).Select(x => x.Id).ToArrayAsync(ct);
        var serials = trackedIds.Length == 0 ? [] : await db.StockSerials.Where(x => x.WarehouseId == request.WarehouseId && trackedIds.Contains(x.StockItemId)
                && (x.Status == StockSerialStatus.Available || x.Status == StockSerialStatus.Reserved)).ToListAsync(ct);
        foreach (var balance in balances.Where(x => trackedIds.Contains(x.StockItemId)))
        {
            var current = serials.Where(x => x.StockItemId == balance.StockItemId && x.BinCode == balance.BinCode && x.LotNumber == balance.LotNumber).ToArray();
            if (current.Length != balance.QtyOnHand || current.Count(x => x.Status == StockSerialStatus.Reserved) != balance.QtyReserved)
                return Error.Conflict("inventory.cycle_count.serial_balance_mismatch", $"Serial records do not match the on-hand and reserved balance for item {balance.StockItemId}.");
        }
        var now = clock.UtcNow;
        var countNumber = $"CC-{clock.TodayUtc:yyyyMM}-{(await db.CycleCounts.CountAsync(ct) + 1):D4}";
        var created = CycleCount.Create(tenant.TenantId, countNumber, request.WarehouseId, now);
        if (created.IsFailure) return created.Error;
        var count = created.Value;
        db.CycleCounts.Add(count);
        var lines = balances.Select(balance => CycleCountLine.Create(tenant.TenantId, count.Id, balance,
            trackedIds.Contains(balance.StockItemId)
                ? serials.Where(x => x.StockItemId == balance.StockItemId && x.BinCode == balance.BinCode && x.LotNumber == balance.LotNumber).Select(x => x.SerialNumber)
                : null)).ToList();
        db.CycleCountLines.AddRange(lines);
        await db.SaveChangesAsync(ct);
        var warehouseCode = await db.Warehouses.Where(x => x.Id == request.WarehouseId).Select(x => x.Code).FirstAsync(ct);
        return new CycleCountSummaryDto(count.Id, count.Number, count.WarehouseId, warehouseCode, count.Status, count.StartedAt, lines.Count, 0, 0m);
    }
}

public sealed record GetCycleCountsQuery : IQuery<IReadOnlyList<CycleCountSummaryDto>>;
public sealed class GetCycleCountsHandler(IInventoryDbContext db)
    : IRequestHandler<GetCycleCountsQuery, Result<IReadOnlyList<CycleCountSummaryDto>>>
{
    public async Task<Result<IReadOnlyList<CycleCountSummaryDto>>> Handle(GetCycleCountsQuery request, CancellationToken ct)
    {
        var counts = await db.CycleCounts.AsNoTracking().OrderByDescending(x => x.StartedAt).Take(50).ToListAsync(ct);
        var ids = counts.Select(x => x.Id).ToArray();
        var lines = await db.CycleCountLines.AsNoTracking().Where(x => ids.Contains(x.CycleCountId)).ToListAsync(ct);
        var warehouses = await db.Warehouses.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Code, ct);
        var byCount = lines.GroupBy(x => x.CycleCountId).ToDictionary(x => x.Key, x => x.ToList());
        return counts.Select(count =>
        {
            var rows = byCount.GetValueOrDefault(count.Id, []);
            return new CycleCountSummaryDto(count.Id, count.Number, count.WarehouseId, warehouses.GetValueOrDefault(count.WarehouseId, string.Empty), count.Status,
                count.StartedAt, rows.Count, rows.Count(x => x.CountedQuantity is not null), rows.Where(x => x.CountedQuantity is not null).Sum(x => x.CountedQuantity!.Value - x.ExpectedQuantity));
        }).ToList();
    }
}

public sealed record GetCycleCountDetailsQuery(Guid CountId) : IQuery<CycleCountDetailsDto>;
public sealed class GetCycleCountDetailsHandler(IInventoryDbContext db)
    : IRequestHandler<GetCycleCountDetailsQuery, Result<CycleCountDetailsDto>>
{
    public async Task<Result<CycleCountDetailsDto>> Handle(GetCycleCountDetailsQuery request, CancellationToken ct)
    {
        var count = await db.CycleCounts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.CountId, ct);
        if (count is null) return Error.NotFound("inventory.cycle_count.not_found", "Cycle count was not found.");
        var lines = await db.CycleCountLines.AsNoTracking().Where(x => x.CycleCountId == count.Id).OrderBy(x => x.BinCode).ThenBy(x => x.LotNumber).ToListAsync(ct);
        var itemIds = lines.Select(x => x.StockItemId).Distinct().ToArray();
        var items = await db.StockItems.AsNoTracking().Where(x => itemIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => (x.Sku, x.Name, x.IsSerialTracked), ct);
        var warehouseCode = await db.Warehouses.AsNoTracking().Where(x => x.Id == count.WarehouseId).Select(x => x.Code).FirstOrDefaultAsync(ct) ?? string.Empty;
        var detailLines = lines.Select(line =>
        {
            items.TryGetValue(line.StockItemId, out var item);
            return new CycleCountLineDto(line.Id, line.StockBalanceId, line.StockItemId, item.Sku ?? string.Empty, item.Name ?? string.Empty,
                line.BinCode, line.LotNumber, line.ExpirationDate, line.ExpectedQuantity, line.CountedQuantity,
                line.CountedQuantity is { } counted ? counted - line.ExpectedQuantity : null, item.IsSerialTracked,
                line.GetExpectedSerials(), line.GetCountedSerials());
        }).ToList();
        var summary = new CycleCountSummaryDto(count.Id, count.Number, count.WarehouseId, warehouseCode, count.Status, count.StartedAt,
            detailLines.Count, detailLines.Count(x => x.CountedQuantity is not null), detailLines.Where(x => x.VarianceQuantity is not null).Sum(x => x.VarianceQuantity ?? 0m));
        return new CycleCountDetailsDto(summary, detailLines);
    }
}

public sealed record RecordCycleCountLineCommand(Guid LineId, decimal? CountedQuantity = null, IReadOnlyCollection<string>? CountedSerialNumbers = null) : ICommand;
public sealed class RecordCycleCountLineValidator : AbstractValidator<RecordCycleCountLineCommand>
{
    public RecordCycleCountLineValidator()
    {
        RuleFor(x => x.LineId).NotEmpty();
        RuleFor(x => x.CountedQuantity).GreaterThanOrEqualTo(0).When(x => x.CountedQuantity.HasValue);
        RuleFor(x => x.CountedSerialNumbers).Must(x => x is null || (x.Count <= 5000 && x.All(s => !string.IsNullOrWhiteSpace(s) && s.Trim().Length <= 100)))
            .WithMessage("Enter at most 5,000 serial values, each no longer than 100 characters.");
        RuleFor(x => x).Must(x => (x.CountedQuantity is null) != (x.CountedSerialNumbers is null))
            .WithMessage("Provide either a quantity or a serial scan list.");
    }
}
public sealed class RecordCycleCountLineHandler(IInventoryDbContext db)
    : IRequestHandler<RecordCycleCountLineCommand, Result>
{
    public async Task<Result> Handle(RecordCycleCountLineCommand request, CancellationToken ct)
    {
        var line = await db.CycleCountLines.FirstOrDefaultAsync(x => x.Id == request.LineId, ct);
        if (line is null) return Error.NotFound("inventory.cycle_count.line_not_found", "Count line was not found.");
        var count = await db.CycleCounts.FirstOrDefaultAsync(x => x.Id == line.CycleCountId, ct);
        if (count is null) return Error.NotFound("inventory.cycle_count.not_found", "Cycle count was not found.");
        if (count.Status != CycleCountStatus.Open) return Error.Conflict("inventory.cycle_count.not_open", "A posted cycle count cannot be changed.");
        var item = await db.StockItems.FirstOrDefaultAsync(x => x.Id == line.StockItemId, ct);
        if (item is null) return Error.NotFound("inventory.item.not_found", "Stock item was not found.");
        if (item.IsSerialTracked && request.CountedSerialNumbers is null)
            return Error.Validation("inventory.cycle_count.serial_scan_required", "Scan or enter the serial number for every physical unit.");
        if (!item.IsSerialTracked && (request.CountedSerialNumbers is not null || request.CountedQuantity is null))
            return Error.Validation("inventory.cycle_count.quantity_required", "Enter a quantity for this non-serialized item.");
        var result = item.IsSerialTracked
            ? line.RecordSerialCount(request.CountedSerialNumbers!)
            : line.RecordCount(request.CountedQuantity!.Value);
        if (result.IsFailure) return result;
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record RefreshCycleCountCommand(Guid CountId) : ICommand;
public sealed class RefreshCycleCountHandler(IInventoryDbContext db) : IRequestHandler<RefreshCycleCountCommand, Result>
{
    public async Task<Result> Handle(RefreshCycleCountCommand request, CancellationToken ct)
    {
        var count = await db.CycleCounts.FirstOrDefaultAsync(x => x.Id == request.CountId, ct);
        if (count is null) return Error.NotFound("inventory.cycle_count.not_found", "Cycle count was not found.");
        if (count.Status != CycleCountStatus.Open) return Error.Conflict("inventory.cycle_count.not_open", "A posted cycle count cannot be refreshed.");
        var balances = await db.StockBalances.Where(x => x.WarehouseId == count.WarehouseId).ToListAsync(ct);
        var balanceIds = balances.Select(x => x.Id).ToArray();
        var lines = await db.CycleCountLines.Where(x => x.CycleCountId == count.Id).ToListAsync(ct);
        var byBalance = lines.ToDictionary(x => x.StockBalanceId);
        var trackedIds = await db.StockItems.Where(x => x.IsSerialTracked).Select(x => x.Id).ToArrayAsync(ct);
        var serials = trackedIds.Length == 0 ? [] : await db.StockSerials.Where(x => x.WarehouseId == count.WarehouseId && trackedIds.Contains(x.StockItemId)
                && (x.Status == StockSerialStatus.Available || x.Status == StockSerialStatus.Reserved)).ToListAsync(ct);
        foreach (var balance in balances)
        {
            var currentSerials = trackedIds.Contains(balance.StockItemId)
                ? serials.Where(x => x.StockItemId == balance.StockItemId && x.BinCode == balance.BinCode && x.LotNumber == balance.LotNumber).Select(x => x.SerialNumber)
                : null;
            if (trackedIds.Contains(balance.StockItemId) && (currentSerials!.Count() != balance.QtyOnHand || serials.Count(x => x.StockItemId == balance.StockItemId && x.BinCode == balance.BinCode && x.LotNumber == balance.LotNumber && x.Status == StockSerialStatus.Reserved) != balance.QtyReserved))
                return Error.Conflict("inventory.cycle_count.serial_balance_mismatch", $"Serial records do not match the balance for item {balance.StockItemId}.");
            if (byBalance.TryGetValue(balance.Id, out var line)) line.RefreshSnapshot(balance, currentSerials);
            else if (balance.QtyOnHand != 0 || balance.QtyReserved != 0)
                db.CycleCountLines.Add(CycleCountLine.Create(count.TenantId, count.Id, balance, currentSerials));
        }
        if (lines.Any(x => !balanceIds.Contains(x.StockBalanceId)))
            return Error.Conflict("inventory.cycle_count.balance_missing", "A stock balance was removed. This count cannot be refreshed automatically.");
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record PostCycleCountCommand(Guid CountId) : ICommand;
public sealed class PostCycleCountHandler(IInventoryDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider clock, IDistributedLockProvider locks)
    : IRequestHandler<PostCycleCountCommand, Result>
{
    public async Task<Result> Handle(PostCycleCountCommand request, CancellationToken ct)
    {
        await using var lease = await locks.TryAcquireAsync($"inventory:{tenant.TenantId}:cycle-count:{request.CountId}", TimeSpan.FromSeconds(15), ct);
        if (lease is null) return Error.Conflict("inventory.cycle_count.busy", "This cycle count is already being posted.");
        var count = await db.CycleCounts.FirstOrDefaultAsync(x => x.Id == request.CountId, ct);
        if (count is null) return Error.NotFound("inventory.cycle_count.not_found", "Cycle count was not found.");
        if (count.Status != CycleCountStatus.Open) return Error.Conflict("inventory.cycle_count.not_open", "Cycle count has already been posted.");
        var lines = await db.CycleCountLines.Where(x => x.CycleCountId == count.Id).ToListAsync(ct);
        if (lines.Any(x => x.CountedQuantity is null)) return Error.Conflict("inventory.cycle_count.incomplete", "Record a count for every line before posting.");
        var activeBalanceIds = await db.StockBalances.Where(x => x.WarehouseId == count.WarehouseId && (x.QtyOnHand != 0 || x.QtyReserved != 0))
            .Select(x => x.Id).ToListAsync(ct);
        if (activeBalanceIds.Except(lines.Select(x => x.StockBalanceId)).Any())
            return Error.Conflict("inventory.cycle_count.new_balance", "Stock changed after the snapshot. Refresh the count, recount, and try posting again.");
        var balanceIds = lines.Select(x => x.StockBalanceId).ToArray();
        var balances = await db.StockBalances.Where(x => balanceIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var trackedItemIds = lines.Select(x => x.StockItemId).Distinct().ToArray();
        var items = await db.StockItems.Where(x => trackedItemIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var serializedItemIds = items.Values.Where(x => x.IsSerialTracked).Select(x => x.Id).ToArray();
        var currentSerials = serializedItemIds.Length == 0 ? [] : await db.StockSerials.Where(x => x.WarehouseId == count.WarehouseId
                && serializedItemIds.Contains(x.StockItemId) && (x.Status == StockSerialStatus.Available || x.Status == StockSerialStatus.Reserved))
            .ToListAsync(ct);
        var duplicateScans = lines.Where(x => items.GetValueOrDefault(x.StockItemId)?.IsSerialTracked == true)
            .SelectMany(x => x.GetCountedSerials().Select(serial => (x.StockItemId, Serial: serial)))
            .GroupBy(x => (x.StockItemId, x.Serial)).Any(x => x.Count() > 1);
        if (duplicateScans) return Error.Validation("inventory.cycle_count.duplicate_serial_scan", "A serial number was scanned more than once in this cycle count.");
        var serialPlans = new Dictionary<Guid, (List<StockSerial> Missing, List<string> New)>();
        foreach (var line in lines)
        {
            if (!balances.TryGetValue(line.StockBalanceId, out var balance)) return Error.Conflict("inventory.cycle_count.balance_missing", "A stock balance from the snapshot no longer exists.");
            if (balance.QtyOnHand != line.ExpectedQuantity || balance.QtyReserved != line.ExpectedReservedQuantity)
                return Error.Conflict("inventory.cycle_count.stale_snapshot", "Stock or reservations changed after this count began. Recount before posting.");
            var counted = line.CountedQuantity!.Value;
            if (counted < balance.QtyReserved) return Error.Conflict("inventory.cycle_count.below_reserved", $"Counted quantity for {line.BinCode}/{line.LotNumber} is below reserved stock.");
            if (!items.TryGetValue(line.StockItemId, out var item)) return Error.NotFound("inventory.item.not_found", "A stock item in this cycle count was not found.");
            if (!item.IsSerialTracked) continue;
            if (line.CountedSerialNumbers is null)
                return Error.Conflict("inventory.cycle_count.serial_scan_required", "Scan the serials on this line before posting, including confirming an empty scan if none are present.");

            var existing = currentSerials.Where(x => x.StockItemId == line.StockItemId && x.BinCode == line.BinCode && x.LotNumber == line.LotNumber).ToList();
            var expected = line.GetExpectedSerials().ToHashSet(StringComparer.OrdinalIgnoreCase);
            var currentNumbers = existing.Select(x => x.SerialNumber).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (!expected.SetEquals(currentNumbers))
                return Error.Conflict("inventory.cycle_count.serial_snapshot_stale", "The serialized stock snapshot changed. Refresh the count and scan again.");

            var countedSerials = line.GetCountedSerials();
            var countedSet = countedSerials.ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (existing.Any(x => x.Status == StockSerialStatus.Reserved && !countedSet.Contains(x.SerialNumber)))
                return Error.Conflict("inventory.cycle_count.reserved_serial_missing", "A reserved serial is missing from the physical count. Resolve its reservation before posting.");

            var knownScans = countedSerials.Count == 0 ? [] : await db.StockSerials.Where(x => x.StockItemId == line.StockItemId
                    && countedSerials.Contains(x.SerialNumber)).ToListAsync(ct);
            if (knownScans.Any(x => x.WarehouseId != count.WarehouseId || x.BinCode != line.BinCode || x.LotNumber != line.LotNumber
                    || (x.Status != StockSerialStatus.Available && x.Status != StockSerialStatus.Reserved)))
                return Error.Conflict("inventory.cycle_count.serial_elsewhere", "A scanned serial is registered in another location or has already been issued.");

            var missing = existing.Where(x => x.Status == StockSerialStatus.Available && !countedSet.Contains(x.SerialNumber)).ToList();
            var currentSet = existing.Select(x => x.SerialNumber).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var newSerials = countedSerials.Where(x => !currentSet.Contains(x)).ToList();
            serialPlans[line.Id] = (missing, newSerials);
        }

        foreach (var line in lines)
        {
            var balance = balances[line.StockBalanceId];
            if (serialPlans.TryGetValue(line.Id, out var plan))
            {
                foreach (var serial in plan.Missing)
                {
                    var issue = serial.Issue(count.Number, clock.UtcNow);
                    if (issue.IsFailure) return issue;
                }
                foreach (var serialNumber in plan.New)
                    db.StockSerials.Add(StockSerial.Receive(tenant.TenantId, line.StockItemId, count.WarehouseId,
                        serialNumber, count.Number, clock.UtcNow, line.BinCode, line.LotNumber));

                if (plan.Missing.Count > 0)
                {
                    var issueAdjustment = balance.Adjust(-plan.Missing.Count);
                    if (issueAdjustment.IsFailure) return issueAdjustment;
                    db.StockMovements.Add(StockMovement.Record(tenant.TenantId, MovementType.Issue, line.StockItemId,
                        count.WarehouseId, null, plan.Missing.Count, count.Number, clock.UtcNow, line.LotNumber, line.ExpirationDate));
                    db.StageIntegrationEvent(new InventoryAdjusted(tenant.TenantId, line.StockItemId, count.WarehouseId, -plan.Missing.Count, count.Number));
                }
                if (plan.New.Count > 0)
                {
                    var receiptAdjustment = balance.Adjust(plan.New.Count);
                    if (receiptAdjustment.IsFailure) return receiptAdjustment;
                    db.StockMovements.Add(StockMovement.Record(tenant.TenantId, MovementType.Receipt, line.StockItemId,
                        null, count.WarehouseId, plan.New.Count, count.Number, clock.UtcNow, line.LotNumber, line.ExpirationDate));
                    db.StageIntegrationEvent(new InventoryAdjusted(tenant.TenantId, line.StockItemId, count.WarehouseId, plan.New.Count, count.Number));
                }
                continue;
            }
            var delta = line.CountedQuantity!.Value - line.ExpectedQuantity;
            if (delta == 0) continue;
            var result = balance.Adjust(delta);
            if (result.IsFailure) return result;
            db.StockMovements.Add(StockMovement.Record(tenant.TenantId, MovementType.Adjustment, line.StockItemId,
                delta < 0 ? count.WarehouseId : null, delta > 0 ? count.WarehouseId : null, Math.Abs(delta), count.Number, clock.UtcNow, line.LotNumber, line.ExpirationDate));
            db.StageIntegrationEvent(new InventoryAdjusted(tenant.TenantId, line.StockItemId, count.WarehouseId, delta, count.Number));
        }

        var posted = count.Post(clock.UtcNow, user.UserId);
        if (posted.IsFailure) return posted;
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}
