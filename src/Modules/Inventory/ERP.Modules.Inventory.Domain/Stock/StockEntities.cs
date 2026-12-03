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
    public decimal ReorderPoint { get; private set; }
    public bool IsActive { get; private set; } = true;

    public static Result<StockItem> Create(
        Guid tenantId,
        string sku,
        string name,
        string uom = "EA",
        decimal reorderPoint = 0m)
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

        var item = new StockItem
        {
            Sku = sku.Trim().ToUpperInvariant(),
            Name = name.Trim(),
            Uom = string.IsNullOrWhiteSpace(uom) ? "EA" : uom.Trim().ToUpperInvariant(),
            ReorderPoint = decimal.Round(reorderPoint, 4, MidpointRounding.AwayFromZero),
            IsActive = true
        };
        item.AssignTenant(tenantId);
        return item;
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
    public decimal QtyOnHand { get; private set; }
    public decimal QtyReserved { get; private set; }

    public decimal QtyAvailable => QtyOnHand - QtyReserved;

    public static StockBalance Create(
        Guid tenantId,
        Guid stockItemId,
        Guid warehouseId,
        string binCode = "DEFAULT",
        string? lotNumber = null)
    {
        var bal = new StockBalance
        {
            StockItemId = stockItemId,
            WarehouseId = warehouseId,
            BinCode = string.IsNullOrWhiteSpace(binCode) ? "DEFAULT" : binCode.Trim().ToUpperInvariant(),
            LotNumber = lotNumber?.Trim().ToUpperInvariant(),
            QtyOnHand = 0m,
            QtyReserved = 0m
        };
        bal.AssignTenant(tenantId);
        return bal;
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
        string? lotNumber = null)
    {
        var m = new StockMovement
        {
            Type = type,
            StockItemId = stockItemId,
            FromWarehouseId = fromWarehouseId,
            ToWarehouseId = toWarehouseId,
            Quantity = decimal.Round(quantity, 4, MidpointRounding.AwayFromZero),
            LotNumber = lotNumber?.Trim().ToUpperInvariant(),
            Reference = reference.Trim(),
            MovedAt = movedAt
        };
        m.AssignTenant(tenantId);
        return m;
    }
}
