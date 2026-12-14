using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Inventory.Domain.Stock;

public enum MovementType
{
    Receipt = 1,
    Issue = 2,
    Transfer = 3,
    Adjustment = 4
}

public sealed class StockItem : AggregateRoot, IAuditable
{
    private StockItem()
    {
    }

    public string Sku { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string Uom { get; private set; } = "EA";
    public string? BarcodeValue { get; private set; }
    public bool IsSerialTracked { get; private set; }
    public decimal ReorderPoint { get; private set; }
    public bool IsActive { get; private set; } = true;

    public static Result<StockItem> Create(
        Guid tenantId,
        string sku,
        string name,
        string uom = "EA",
        decimal reorderPoint = 0m,
        string? barcodeValue = null,
        bool isSerialTracked = false)
    {
        if (string.IsNullOrWhiteSpace(sku))
        {
            return Error.Validation("inventory.item.sku_required", "SKU is required.");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return Error.Validation("inventory.item.name_required", "Item name is required.");
        }

        if (reorderPoint < 0m)
        {
            return Error.Validation("inventory.item.reorder_negative", "Reorder point cannot be negative.");
        }
        if (barcodeValue?.Trim().Length > 64)
            return Error.Validation("inventory.item.barcode_too_long", "Barcode value cannot exceed 64 characters.");

        var item = new StockItem
        {
            Sku = sku.Trim().ToUpperInvariant(),
            Name = name.Trim(),
            Uom = string.IsNullOrWhiteSpace(uom) ? "EA" : uom.Trim().ToUpperInvariant(),
            BarcodeValue = string.IsNullOrWhiteSpace(barcodeValue) ? null : barcodeValue.Trim(),
            IsSerialTracked = isSerialTracked,
            ReorderPoint = decimal.Round(reorderPoint, 4, MidpointRounding.AwayFromZero),
            IsActive = true
        };
        item.AssignTenant(tenantId);
        return item;
    }
}

public enum StockSerialStatus { Available = 1, Reserved = 2, Issued = 3 }
public enum StockReservationStatus { Active = 1, Picked = 2, Released = 3 }

public sealed class StockReservation : AggregateRoot, IAuditable
{
    private StockReservation() { }
    public Guid StockItemId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public Guid StockBalanceId { get; private set; }
    public string Reference { get; private set; } = string.Empty;
    public decimal Quantity { get; private set; }
    public decimal? PickedQuantity { get; private set; }
    public StockReservationStatus Status { get; private set; }
    public string? SerialNumbers { get; private set; }

    public static StockReservation Create(Guid tenantId, Guid itemId, Guid warehouseId, Guid balanceId, string reference, decimal quantity, IEnumerable<string>? serialNumbers = null)
    {
        var values = serialNumbers?.Select(x => x.Trim().ToUpperInvariant()).Where(x => x.Length > 0).ToArray() ?? [];
        var reservation = new StockReservation
        {
            StockItemId = itemId, WarehouseId = warehouseId, StockBalanceId = balanceId,
            Reference = reference.Trim(), Quantity = decimal.Round(quantity, 4, MidpointRounding.AwayFromZero),
            Status = StockReservationStatus.Active,
            SerialNumbers = values.Length == 0 ? null : string.Join('\n', values)
        };
        reservation.AssignTenant(tenantId);
        return reservation;
    }

    public IReadOnlyList<string> GetSerialNumbers() => string.IsNullOrWhiteSpace(SerialNumbers)
        ? [] : SerialNumbers.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public Result CompletePick(decimal pickedQuantity)
    {
        if (Status != StockReservationStatus.Active) return Error.Conflict("inventory.reservation.not_active", "Reservation is no longer active.");
        if (pickedQuantity < 0m || pickedQuantity > Quantity) return Error.Validation("inventory.reservation.pick_invalid", "Picked quantity exceeds the reserved quantity.");
        PickedQuantity = decimal.Round(pickedQuantity, 4, MidpointRounding.AwayFromZero);
        Status = StockReservationStatus.Picked;
        return Result.Success();
    }

    public Result Release()
    {
        if (Status != StockReservationStatus.Active) return Error.Conflict("inventory.reservation.not_active", "Reservation is no longer active.");
        Status = StockReservationStatus.Released;
        return Result.Success();
    }
}

public sealed class StockSerial : AggregateRoot, IAuditable
{
    private StockSerial() { }
    public Guid StockItemId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public string BinCode { get; private set; } = "DEFAULT";
    public string? LotNumber { get; private set; }
    public string SerialNumber { get; private set; } = string.Empty;
    public string? RfidEpc { get; private set; }
    public StockSerialStatus Status { get; private set; }
    public string? ReservationReference { get; private set; }
    public string ReceivedReference { get; private set; } = string.Empty;
    public DateTimeOffset ReceivedAt { get; private set; }
    public DateTimeOffset? IssuedAt { get; private set; }
    public string? IssuedReference { get; private set; }

    public static StockSerial Receive(Guid tenantId, Guid stockItemId, Guid warehouseId, string serialNumber, string reference, DateTimeOffset receivedAt, string binCode = "DEFAULT", string? lotNumber = null)
    {
        var serial = new StockSerial
        {
            StockItemId = stockItemId, WarehouseId = warehouseId,
            BinCode = string.IsNullOrWhiteSpace(binCode) ? "DEFAULT" : binCode.Trim().ToUpperInvariant(),
            LotNumber = string.IsNullOrWhiteSpace(lotNumber) ? null : lotNumber.Trim().ToUpperInvariant(),
            SerialNumber = serialNumber.Trim(), Status = StockSerialStatus.Available,
            ReceivedReference = reference.Trim(), ReceivedAt = receivedAt
        };
        serial.AssignTenant(tenantId);
        return serial;
    }

    public Result Reserve(string reference)
    {
        if (Status != StockSerialStatus.Available)
            return Error.Conflict("inventory.serial.not_available", $"Serial '{SerialNumber}' is not available for reservation.");
        Status = StockSerialStatus.Reserved;
        ReservationReference = reference.Trim();
        return Result.Success();
    }

    public Result ReleaseReservation(string reference)
    {
        if (Status != StockSerialStatus.Reserved || !string.Equals(ReservationReference, reference.Trim(), StringComparison.OrdinalIgnoreCase))
            return Error.Conflict("inventory.serial.reservation_mismatch", $"Serial '{SerialNumber}' is not reserved for '{reference}'.");
        Status = StockSerialStatus.Available;
        ReservationReference = null;
        return Result.Success();
    }

    public Result AssignRfidEpc(string epc)
    {
        if (string.IsNullOrWhiteSpace(epc)) return Error.Validation("inventory.rfid.epc_required", "RFID EPC is required.");
        if (epc.Trim().Length > 128) return Error.Validation("inventory.rfid.epc_too_long", "RFID EPC cannot exceed 128 characters.");
        RfidEpc = epc.Trim().ToUpperInvariant();
        return Result.Success();
    }

    public Result Issue(string reference, DateTimeOffset issuedAt)
    {
        if (Status == StockSerialStatus.Reserved && !string.Equals(ReservationReference, reference.Trim(), StringComparison.OrdinalIgnoreCase))
            return Error.Conflict("inventory.serial.reserved_for_another_reference", $"Serial '{SerialNumber}' is reserved for '{ReservationReference}'.");
        if (Status is not (StockSerialStatus.Available or StockSerialStatus.Reserved))
            return Error.Conflict("inventory.serial.not_available", $"Serial '{SerialNumber}' is not available to issue.");
        Status = StockSerialStatus.Issued;
        ReservationReference = null;
        IssuedReference = reference.Trim();
        IssuedAt = issuedAt;
        return Result.Success();
    }
}

public sealed class StockBalance : AggregateRoot, IAuditable
{
    private StockBalance()
    {
    }

    public Guid StockItemId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public string BinCode { get; private set; } = "DEFAULT";
    public string? LotNumber { get; private set; }
    public DateOnly? ExpirationDate { get; private set; }
    public decimal QtyOnHand { get; private set; }
    public decimal QtyReserved { get; private set; }

    public decimal QtyAvailable => QtyOnHand - QtyReserved;

    public static StockBalance Create(
        Guid tenantId,
        Guid stockItemId,
        Guid warehouseId,
        string binCode = "DEFAULT",
        string? lotNumber = null,
        DateOnly? expirationDate = null)
    {
        var bal = new StockBalance
        {
            StockItemId = stockItemId,
            WarehouseId = warehouseId,
            BinCode = string.IsNullOrWhiteSpace(binCode) ? "DEFAULT" : binCode.Trim().ToUpperInvariant(),
            LotNumber = lotNumber?.Trim().ToUpperInvariant(),
            ExpirationDate = expirationDate,
            QtyOnHand = 0m,
            QtyReserved = 0m
        };
        bal.AssignTenant(tenantId);
        return bal;
    }

    public Result SetExpirationDate(DateOnly? expirationDate)
    {
        if (expirationDate is not null && string.IsNullOrWhiteSpace(LotNumber))
            return Error.Validation("inventory.stock.expiration_requires_lot", "An expiration date requires a lot number.");
        if (ExpirationDate is not null && expirationDate is not null && ExpirationDate != expirationDate)
            return Error.Conflict("inventory.stock.lot_expiration_conflict", "The same lot cannot have different expiration dates.");
        if (expirationDate is not null) ExpirationDate = expirationDate;
        return Result.Success();
    }

    public Result Adjust(decimal delta)
    {
        var next = QtyOnHand + decimal.Round(delta, 4, MidpointRounding.AwayFromZero);
        if (next < QtyReserved)
        {
            return Error.Conflict(
                "inventory.stock.below_reserved",
                $"Adjustment would reduce on-hand ({next:N2}) below reserved quantity ({QtyReserved:N2}).");
        }

        QtyOnHand = next;
        return Result.Success();
    }

    public Result Reserve(decimal qty)
    {
        if (qty <= 0m)
        {
            return Error.Validation("inventory.stock.qty_invalid", "Reservation quantity must be positive.");
        }

        if (qty > QtyAvailable)
        {
            return Error.Conflict(
                "inventory.stock.insufficient",
                $"Requested {qty:N2} exceeds available quantity {QtyAvailable:N2}.");
        }

        QtyReserved += decimal.Round(qty, 4, MidpointRounding.AwayFromZero);
        return Result.Success();
    }

    public Result ReleaseReservation(decimal qty)
    {
        if (qty <= 0m || qty > QtyReserved)
            return Error.Conflict("inventory.stock.reservation_release_invalid", "Cannot release more reserved quantity than the balance contains.");
        QtyReserved -= decimal.Round(qty, 4, MidpointRounding.AwayFromZero);
        return Result.Success();
    }
}

public sealed class StockMovement : AggregateRoot
{
    private StockMovement()
    {
    }

    public MovementType Type { get; private set; }
    public Guid StockItemId { get; private set; }
    public Guid? FromWarehouseId { get; private set; }
    public Guid? ToWarehouseId { get; private set; }
    public decimal Quantity { get; private set; }
    public string? LotNumber { get; private set; }
    public DateOnly? ExpirationDate { get; private set; }
    public string Reference { get; private set; } = string.Empty;
    public DateTimeOffset MovedAt { get; private set; }

    public static StockMovement Record(
        Guid tenantId,
        MovementType type,
        Guid stockItemId,
        Guid? fromWarehouseId,
        Guid? toWarehouseId,
        decimal quantity,
        string reference,
        DateTimeOffset movedAt,
        string? lotNumber = null,
        DateOnly? expirationDate = null)
    {
        var m = new StockMovement
        {
            Type = type,
            StockItemId = stockItemId,
            FromWarehouseId = fromWarehouseId,
            ToWarehouseId = toWarehouseId,
            Quantity = decimal.Round(quantity, 4, MidpointRounding.AwayFromZero),
            LotNumber = lotNumber?.Trim().ToUpperInvariant(),
            ExpirationDate = expirationDate,
            Reference = reference.Trim(),
            MovedAt = movedAt
        };
        m.AssignTenant(tenantId);
        return m;
    }
}
