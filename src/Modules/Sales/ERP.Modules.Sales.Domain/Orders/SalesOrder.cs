using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Sales.Domain.Orders;

public enum SalesOrderStatus
{
    Draft = 0,
    Confirmed = 1,
    Shipped = 2,
    Cancelled = 3
}

public sealed class SalesOrderLine : Entity
{
    private SalesOrderLine()
    {
    }

    internal SalesOrderLine(Guid salesOrderId, Guid stockItemId, string itemLabel, decimal quantity, decimal unitPrice, decimal discountPct)
    {
        SalesOrderId = salesOrderId;
        StockItemId = stockItemId;
        ItemLabel = itemLabel;
        Quantity = decimal.Round(quantity, 4, MidpointRounding.AwayFromZero);
        UnitPrice = decimal.Round(unitPrice, 4, MidpointRounding.AwayFromZero);
        DiscountPct = decimal.Round(discountPct, 2, MidpointRounding.AwayFromZero);
    }

    public Guid SalesOrderId { get; private set; }
    public Guid StockItemId { get; private set; }
    public string ItemLabel { get; private set; } = string.Empty;
    public decimal Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal DiscountPct { get; private set; }
    public decimal LineTotal => decimal.Round(Quantity * UnitPrice * (1m - DiscountPct / 100m), 4, MidpointRounding.AwayFromZero);
}

public sealed class SalesOrder : AggregateRoot, IAuditable
{
    private readonly List<SalesOrderLine> _lines = [];

    private SalesOrder()
    {
    }

    public string OrderNumber { get; private set; } = string.Empty;
    public Guid CustomerId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public DateOnly OrderDate { get; private set; }
    public string Currency { get; private set; } = "USD";
    public SalesOrderStatus Status { get; private set; } = SalesOrderStatus.Draft;
    public DateTimeOffset? ConfirmedAt { get; private set; }
    public DateTimeOffset? ShippedAt { get; private set; }

    public IReadOnlyCollection<SalesOrderLine> Lines => _lines.AsReadOnly();
    public decimal TotalAmount => _lines.Sum(l => l.LineTotal);

    public static Result<SalesOrder> CreateDraft(
        Guid tenantId,
        string orderNumber,
        Guid customerId,
        Guid warehouseId,
        DateOnly orderDate,
        string currency = "USD")
    {
        if (customerId == Guid.Empty)
        {
            return Error.Validation("sales.order.customer_required", "Customer is required.");
        }

        if (warehouseId == Guid.Empty)
        {
            return Error.Validation("sales.order.warehouse_required", "Fulfillment warehouse is required.");
        }

        var order = new SalesOrder
        {
            OrderNumber = orderNumber.Trim().ToUpperInvariant(),
            CustomerId = customerId,
            WarehouseId = warehouseId,
            OrderDate = orderDate,
            Currency = currency.Trim().ToUpperInvariant(),
            Status = SalesOrderStatus.Draft
        };
        order.AssignTenant(tenantId);
        return order;
    }

    public Result AddLine(Guid stockItemId, string itemLabel, decimal quantity, decimal unitPrice, decimal discountPct = 0m)
    {
        if (Status != SalesOrderStatus.Draft)
        {
            return Error.Conflict("sales.order.not_draft", "Only draft sales orders can be modified.");
        }

        if (stockItemId == Guid.Empty || quantity <= 0m || unitPrice < 0m || discountPct < 0m || discountPct > 100m)
        {
            return Error.Validation("sales.order.line_invalid", "Invalid item, quantity, price, or discount.");
        }

        _lines.Add(new SalesOrderLine(Id, stockItemId, itemLabel.Trim(), quantity, unitPrice, discountPct));
        return Result.Success();
    }

    public Result Confirm(DateTimeOffset confirmedAt)
    {
        if (Status != SalesOrderStatus.Draft)
        {
            return Error.Conflict("sales.order.already_confirmed", $"Order {OrderNumber} is already {Status}.");
        }

        if (_lines.Count == 0)
        {
            return Error.Validation("sales.order.no_lines", "Cannot confirm an empty sales order.");
        }

        Status = SalesOrderStatus.Confirmed;
        ConfirmedAt = confirmedAt;
        return Result.Success();
    }

    public Result Ship(DateTimeOffset shippedAt)
    {
        if (Status != SalesOrderStatus.Confirmed)
        {
            return Error.Conflict("sales.order.not_confirmed", "Order must be confirmed before shipping.");
        }

        Status = SalesOrderStatus.Shipped;
        ShippedAt = shippedAt;
        return Result.Success();
    }
}
