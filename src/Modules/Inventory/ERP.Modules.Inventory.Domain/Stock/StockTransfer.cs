using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Inventory.Domain.Stock;

public enum StockTransferStatus
{
    InTransit = 1,
    Received = 2
}

public sealed class StockTransfer : AggregateRoot, IAuditable
{
    private StockTransfer() { }

    public string TransferNumber { get; private set; } = string.Empty;
    public Guid StockItemId { get; private set; }
    public Guid FromWarehouseId { get; private set; }
    public Guid ToWarehouseId { get; private set; }
    public decimal Quantity { get; private set; }
    public StockTransferStatus Status { get; private set; } = StockTransferStatus.InTransit;
    public DateTimeOffset DispatchedAt { get; private set; }
    public DateTimeOffset? ReceivedAt { get; private set; }

    public static Result<StockTransfer> Create(
        Guid tenantId,
        string transferNumber,
        Guid stockItemId,
        Guid fromWarehouseId,
        Guid toWarehouseId,
        decimal quantity,
        DateTimeOffset now)
    {
        if (fromWarehouseId == toWarehouseId)
            return Error.Validation("inventory.transfer.same_warehouse", "Source and destination warehouses must differ.");
        if (quantity <= 0m)
            return Error.Validation("inventory.transfer.qty_invalid", "Transfer quantity must be positive.");

        var entity = new StockTransfer
        {
            TransferNumber = transferNumber.Trim(),
            StockItemId = stockItemId,
            FromWarehouseId = fromWarehouseId,
            ToWarehouseId = toWarehouseId,
            Quantity = decimal.Round(quantity, 4, MidpointRounding.AwayFromZero),
            Status = StockTransferStatus.InTransit,
            DispatchedAt = now
        };
        entity.AssignTenant(tenantId);
        return entity;
    }

    public Result MarkReceived(DateTimeOffset now)
    {
        if (Status != StockTransferStatus.InTransit)
            return Error.Conflict("inventory.transfer.already_received", "Transfer has already been received.");

        Status = StockTransferStatus.Received;
        ReceivedAt = now;
        return Result.Success();
    }
}

public sealed class ItemValuation : AggregateRoot, IAuditable
{
    private ItemValuation() { }

    public Guid StockItemId { get; private set; }
    public decimal WeightedAvgUnitCost { get; private set; }
    public decimal ValuedQuantity { get; private set; }
    public string Currency { get; private set; } = "USD";

    public static ItemValuation Create(Guid tenantId, Guid stockItemId, decimal unitCost, decimal quantity, string currency = "USD")
    {
        var entity = new ItemValuation
        {
            StockItemId = stockItemId,
            WeightedAvgUnitCost = decimal.Round(unitCost, 4, MidpointRounding.AwayFromZero),
            ValuedQuantity = decimal.Round(Math.Max(0m, quantity), 4, MidpointRounding.AwayFromZero),
            Currency = currency.Trim().ToUpperInvariant()
        };
        entity.AssignTenant(tenantId);
        return entity;
    }

    public void ApplyReceiptCost(decimal incomingQty, decimal incomingUnitCost)
    {
        if (incomingQty <= 0m || incomingUnitCost < 0m) return;
        var currentVal = ValuedQuantity * WeightedAvgUnitCost;
        var incomingVal = incomingQty * incomingUnitCost;
        var totalQty = ValuedQuantity + incomingQty;
        WeightedAvgUnitCost = totalQty > 0m
            ? decimal.Round((currentVal + incomingVal) / totalQty, 4, MidpointRounding.AwayFromZero)
            : decimal.Round(incomingUnitCost, 4, MidpointRounding.AwayFromZero);
        ValuedQuantity = decimal.Round(totalQty, 4, MidpointRounding.AwayFromZero);
    }
}
