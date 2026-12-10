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
    string? BarcodeValue,
    decimal ReorderPoint,
    decimal TotalOnHand,
    decimal TotalReserved,
    decimal TotalAvailable,
    bool IsLowStock,
    bool IsSerialTracked);

public sealed record StockMovementDto(
    Guid Id,
    MovementType Type,
    string Sku,
    string ItemName,
    string? FromWarehouse,
    string? ToWarehouse,
    decimal Quantity,
    string? LotNumber,
    DateOnly? ExpirationDate,
    string Reference,
    DateTimeOffset MovedAt);

public sealed record CreateStockItemCommand(
    string Sku,
    string Name,
    string Uom = "EA",
    decimal ReorderPoint = 0m,
    string? BarcodeValue = null,
    bool IsSerialTracked = false) : ICommand<StockItemDto>;

public sealed class CreateStockItemValidator : AbstractValidator<CreateStockItemCommand>
{
    public CreateStockItemValidator()
    {
        RuleFor(x => x.Sku).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Uom).NotEmpty().MaximumLength(16);
        RuleFor(x => x.ReorderPoint).GreaterThanOrEqualTo(0);
        RuleFor(x => x.BarcodeValue).MaximumLength(64);
        RuleFor(x => x).Must(x => !x.IsSerialTracked || string.Equals(x.Uom, "EA", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Serial-tracked stock must use the EA unit of measure.");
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

        var barcode = string.IsNullOrWhiteSpace(request.BarcodeValue) ? null : request.BarcodeValue.Trim();
        if (barcode is not null && await db.StockItems.AnyAsync(i => i.BarcodeValue == barcode, ct))
            return Error.Conflict("inventory.item.duplicate_barcode", $"Barcode '{barcode}' is already assigned to a stock item.");

        var created = StockItem.Create(tenantContext.TenantId, sku, request.Name, request.Uom, request.ReorderPoint, barcode, request.IsSerialTracked);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var item = created.Value;
        db.StockItems.Add(item);
        await db.SaveChangesAsync(ct);

        return new StockItemDto(item.Id, item.Sku, item.Name, item.Uom, item.BarcodeValue, item.ReorderPoint, 0m, 0m, 0m, false, item.IsSerialTracked);
    }
}

public sealed record AdjustStockCommand(
    Guid StockItemId,
    Guid WarehouseId,
    decimal QuantityDelta,
    string Reference,
    string BinCode = "DEFAULT",
    string? LotNumber = null,
    DateOnly? ExpirationDate = null,
    IReadOnlyCollection<string>? SerialNumbers = null) : ICommand;

public sealed class AdjustStockValidator : AbstractValidator<AdjustStockCommand>
{
    public AdjustStockValidator()
    {
        RuleFor(x => x.StockItemId).NotEmpty();
        RuleFor(x => x.WarehouseId).NotEmpty();
        RuleFor(x => x.QuantityDelta).NotEqual(0m);
        RuleFor(x => x.Reference).NotEmpty().MaximumLength(120);
        RuleFor(x => x.LotNumber).MaximumLength(64);
        RuleFor(x => x).Must(x => x.ExpirationDate is null || !string.IsNullOrWhiteSpace(x.LotNumber))
            .WithMessage("An expiration date requires a lot number.");
        RuleFor(x => x.SerialNumbers).Must(x => x is null || x.Count <= 500).WithMessage("A transaction can include at most 500 serial numbers.");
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

        var serialNumbers = (request.SerialNumbers ?? []).Select(x => x?.Trim()).Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x!).ToArray();
        if (item.IsSerialTracked)
        {
            if (request.QuantityDelta != decimal.Truncate(request.QuantityDelta) || serialNumbers.Length != Math.Abs(request.QuantityDelta))
                return Error.Validation("inventory.serial.quantity_mismatch", "For serial-tracked items, enter exactly one serial number for each whole unit received or issued.");
            if (serialNumbers.Distinct(StringComparer.OrdinalIgnoreCase).Count() != serialNumbers.Length)
                return Error.Validation("inventory.serial.duplicate_request", "Serial numbers must be unique within the transaction.");
        }
        else if (serialNumbers.Length > 0)
            return Error.Validation("inventory.serial.item_not_tracked", "Serial numbers can only be recorded for serial-tracked items.");

        var whExists = await db.Warehouses.AnyAsync(w => w.Id == request.WarehouseId, ct);
        if (!whExists)
        {
            return Error.NotFound("inventory.warehouse.not_found", "Warehouse was not found.");
        }

        var bin = string.IsNullOrWhiteSpace(request.BinCode) ? "DEFAULT" : request.BinCode.Trim().ToUpperInvariant();
        var lot = request.LotNumber?.Trim().ToUpperInvariant();
        var lotExpiration = request.ExpirationDate;

        if (lot is not null)
        {
            var existingLotExpiration = await db.StockBalances.AsNoTracking()
                .Where(x => x.StockItemId == item.Id && x.LotNumber == lot && x.ExpirationDate != null)
                .Select(x => x.ExpirationDate).FirstOrDefaultAsync(ct);
            if (existingLotExpiration is not null && request.ExpirationDate is not null && existingLotExpiration != request.ExpirationDate)
                return Error.Conflict("inventory.stock.lot_expiration_conflict", "The same lot cannot have different expiration dates.");
            lotExpiration ??= existingLotExpiration;
        }
        if (request.QuantityDelta > 0 && lotExpiration is not null && lotExpiration < DateOnly.FromDateTime(clock.UtcNow.UtcDateTime))
            return Error.Validation("inventory.stock.expiration_past", "A receipt cannot add stock to a lot that is already expired.");

        var balance = await db.StockBalances.FirstOrDefaultAsync(
            b => b.StockItemId == item.Id && b.WarehouseId == request.WarehouseId && b.BinCode == bin && b.LotNumber == lot,
            ct);

        if (item.IsSerialTracked && serialNumbers.Length > 0)
        {
            var normalizedSerials = serialNumbers.Select(x => x.ToUpperInvariant()).ToArray();
            if (request.QuantityDelta > 0)
            {
                if (await db.StockSerials.AnyAsync(x => x.StockItemId == item.Id && normalizedSerials.Contains(x.SerialNumber), ct))
                    return Error.Conflict("inventory.serial.already_registered", "One or more serial numbers have already been registered for this item.");
            }
            else
            {
                var serialRows = await db.StockSerials.Where(x => x.StockItemId == item.Id && x.WarehouseId == request.WarehouseId
                    && x.BinCode == bin && x.LotNumber == lot && normalizedSerials.Contains(x.SerialNumber)
                    && (x.Status == StockSerialStatus.Available || x.Status == StockSerialStatus.Reserved)).ToListAsync(ct);
                if (serialRows.Count != normalizedSerials.Length)
                    return Error.Conflict("inventory.serial.not_available", "Every serial being issued must be available or reserved in the selected warehouse, bin, and lot.");
                if (serialRows.Count(x => x.Status == StockSerialStatus.Reserved) > balance?.QtyReserved)
                    return Error.Conflict("inventory.serial.reservation_mismatch", "Reserved serial records exceed the balance's reserved quantity.");
                if (serialRows.Any(x => x.Status == StockSerialStatus.Reserved))
                {
                    var release = balance?.ReleaseReservation(serialRows.Count(x => x.Status == StockSerialStatus.Reserved))
                        ?? Error.Conflict("inventory.serial.balance_missing", "The stock balance for a reserved serial was not found.");
                    if (release.IsFailure) return release;
                }
                foreach (var serial in serialRows)
                {
                    var issued = serial.Issue(request.Reference, clock.UtcNow);
                    if (issued.IsFailure) return issued;
                }
            }
        }

        if (balance is null)
        {
            balance = StockBalance.Create(tenantContext.TenantId, item.Id, request.WarehouseId, bin, lot, lotExpiration);
            db.StockBalances.Add(balance);
        }

        if (lotExpiration is not null)
        {
            var expirationRes = balance.SetExpirationDate(lotExpiration);
            if (expirationRes.IsFailure) return expirationRes;
        }
        if (request.QuantityDelta < 0 && balance.ExpirationDate is { } expires && expires < DateOnly.FromDateTime(clock.UtcNow.UtcDateTime))
            return Error.Conflict("inventory.stock.expired_lot", "Expired stock cannot be issued.");

        var adjustRes = balance.Adjust(request.QuantityDelta);
        if (adjustRes.IsFailure)
        {
            return adjustRes;
        }

        if (item.IsSerialTracked && request.QuantityDelta > 0)
            foreach (var serialNumber in serialNumbers)
                db.StockSerials.Add(StockSerial.Receive(tenantContext.TenantId, item.Id, request.WarehouseId,
                    serialNumber.ToUpperInvariant(), request.Reference, clock.UtcNow, bin, lot));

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
            lot,
            balance.ExpirationDate));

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

public sealed record StockReplenishmentDto(Guid StockItemId, string Sku, string ItemName, string Uom, decimal ReorderPoint, decimal TotalOnHand, decimal TotalReserved, decimal Available, decimal SuggestedOrderQuantity);
public sealed record GetStockReplenishmentQuery : IQuery<IReadOnlyList<StockReplenishmentDto>>;

public sealed class GetStockReplenishmentHandler(IInventoryDbContext db)
    : IRequestHandler<GetStockReplenishmentQuery, Result<IReadOnlyList<StockReplenishmentDto>>>
{
    public async Task<Result<IReadOnlyList<StockReplenishmentDto>>> Handle(GetStockReplenishmentQuery request, CancellationToken ct)
    {
        var items = await db.StockItems.AsNoTracking().Where(x => x.IsActive && x.ReorderPoint > 0m).OrderBy(x => x.Sku).ToListAsync(ct);
        var balances = await db.StockBalances.AsNoTracking().ToListAsync(ct);
        var byItem = balances.GroupBy(x => x.StockItemId).ToDictionary(x => x.Key, x => x.ToList());
        return items.Select(item =>
        {
            var stock = byItem.GetValueOrDefault(item.Id, []);
            var onHand = stock.Sum(x => x.QtyOnHand);
            var reserved = stock.Sum(x => x.QtyReserved);
            var available = onHand - reserved;
            return new StockReplenishmentDto(item.Id, item.Sku, item.Name, item.Uom, item.ReorderPoint,
                onHand, reserved, available, Math.Max(0m, item.ReorderPoint - available));
        }).Where(x => x.SuggestedOrderQuantity > 0m).ToList();
    }
}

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
                || i.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
                || i.BarcodeValue == term);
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
            return new StockItemDto(i.Id, i.Sku, i.Name, i.Uom, i.BarcodeValue, i.ReorderPoint, onHand, reserved, avail, i.ReorderPoint > 0m && avail <= i.ReorderPoint, i.IsSerialTracked);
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
                m.ExpirationDate,
                m.Reference,
                m.MovedAt);
        }).ToList();
    }
}

public sealed record StockLotBalanceDto(Guid StockItemId, string Sku, string ItemName, Guid WarehouseId, string WarehouseCode, string BinCode, string LotNumber, DateOnly? ExpirationDate, decimal QtyOnHand, decimal QtyReserved, decimal QtyAvailable, bool IsExpired);
public sealed record GetStockLotTraceabilityQuery : IQuery<IReadOnlyList<StockLotBalanceDto>>;
public sealed class GetStockLotTraceabilityHandler(IInventoryDbContext db, IDateTimeProvider clock)
    : IRequestHandler<GetStockLotTraceabilityQuery, Result<IReadOnlyList<StockLotBalanceDto>>>
{
    public async Task<Result<IReadOnlyList<StockLotBalanceDto>>> Handle(GetStockLotTraceabilityQuery request, CancellationToken ct)
    {
        var balances = await db.StockBalances.AsNoTracking().Where(x => x.LotNumber != null || x.ExpirationDate != null)
            .OrderBy(x => x.ExpirationDate ?? DateOnly.MaxValue).ThenBy(x => x.LotNumber).ToListAsync(ct);
        var items = await db.StockItems.AsNoTracking().ToDictionaryAsync(x => x.Id, x => (x.Sku, x.Name), ct);
        var warehouses = await db.Warehouses.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Code, ct);
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        return balances.Select(balance =>
        {
            items.TryGetValue(balance.StockItemId, out var item);
            return new StockLotBalanceDto(balance.StockItemId, item.Sku ?? string.Empty, item.Name ?? string.Empty,
                balance.WarehouseId, warehouses.GetValueOrDefault(balance.WarehouseId, string.Empty), balance.BinCode,
                balance.LotNumber ?? string.Empty, balance.ExpirationDate, balance.QtyOnHand, balance.QtyReserved,
                balance.QtyAvailable, balance.ExpirationDate is { } expiry && expiry < today);
        }).ToList();
    }
}

public sealed record StockSerialDto(Guid Id, Guid StockItemId, string Sku, string ItemName, Guid WarehouseId, string WarehouseCode, string BinCode, string? LotNumber, string SerialNumber, string? RfidEpc, StockSerialStatus Status, string? ReservationReference, string ReceivedReference, DateTimeOffset ReceivedAt, string? IssuedReference, DateTimeOffset? IssuedAt);
public sealed record GetStockSerialsQuery(string? Search = null) : IQuery<IReadOnlyList<StockSerialDto>>;

public sealed class GetStockSerialsHandler(IInventoryDbContext db)
    : IRequestHandler<GetStockSerialsQuery, Result<IReadOnlyList<StockSerialDto>>>
{
    public async Task<Result<IReadOnlyList<StockSerialDto>>> Handle(GetStockSerialsQuery request, CancellationToken ct)
    {
        var serialsQuery = db.StockSerials.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            var normalizedTerm = term.ToUpperInvariant();
            serialsQuery = serialsQuery.Where(x => x.SerialNumber == term || x.RfidEpc == normalizedTerm || x.ReceivedReference == term || x.IssuedReference == term);
        }
        var serials = await serialsQuery.OrderByDescending(x => x.ReceivedAt).Take(500).ToListAsync(ct);
        var items = await db.StockItems.AsNoTracking().ToDictionaryAsync(x => x.Id, x => (x.Sku, x.Name), ct);
        var warehouses = await db.Warehouses.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Code, ct);
        return serials.Select(serial =>
        {
            items.TryGetValue(serial.StockItemId, out var item);
            return new StockSerialDto(serial.Id, serial.StockItemId, item.Sku ?? string.Empty, item.Name ?? string.Empty,
                serial.WarehouseId, warehouses.GetValueOrDefault(serial.WarehouseId, string.Empty), serial.BinCode,
                serial.LotNumber, serial.SerialNumber, serial.RfidEpc, serial.Status, serial.ReservationReference, serial.ReceivedReference, serial.ReceivedAt,
                serial.IssuedReference, serial.IssuedAt);
        }).ToList();
    }
}

public sealed record AssignStockSerialRfidEpcCommand(Guid StockSerialId, string Epc) : ICommand;
public sealed class AssignStockSerialRfidEpcValidator : AbstractValidator<AssignStockSerialRfidEpcCommand>
{
    public AssignStockSerialRfidEpcValidator()
    {
        RuleFor(x => x.StockSerialId).NotEmpty();
        RuleFor(x => x.Epc).NotEmpty().MaximumLength(128);
    }
}

public sealed class AssignStockSerialRfidEpcHandler(IInventoryDbContext db)
    : IRequestHandler<AssignStockSerialRfidEpcCommand, Result>
{
    public async Task<Result> Handle(AssignStockSerialRfidEpcCommand request, CancellationToken ct)
    {
        var serial = await db.StockSerials.FirstOrDefaultAsync(x => x.Id == request.StockSerialId, ct);
        if (serial is null) return Error.NotFound("inventory.serial.not_found", "Stock serial was not found.");
        var epc = request.Epc.Trim().ToUpperInvariant();
        if (await db.StockSerials.AnyAsync(x => x.Id != serial.Id && x.RfidEpc == epc, ct))
            return Error.Conflict("inventory.rfid.epc_in_use", "This RFID EPC is already assigned to another stock serial.");
        var result = serial.AssignRfidEpc(epc);
        if (result.IsFailure) return result;
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}
