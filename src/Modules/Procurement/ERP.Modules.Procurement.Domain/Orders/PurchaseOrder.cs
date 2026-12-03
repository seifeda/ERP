using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Procurement.Domain.Orders;

public enum PurchaseOrderStatus
{
    Draft = 0,
    Approved = 1,
    PartiallyReceived = 2,
    Received = 3,
    Cancelled = 4
}

public sealed class PurchaseOrderLine : Entity
{
    private PurchaseOrderLine()
    {
    }

    internal PurchaseOrderLine(
        Guid purchaseOrderId,
        Guid stockItemId,
        string itemLabel,
        decimal quantity,
        decimal unitPrice)
    {
        PurchaseOrderId = purchaseOrderId;
        StockItemId = stockItemId;
        ItemLabel = itemLabel;
        Quantity = decimal.Round(quantity, 4, MidpointRounding.AwayFromZero);
        UnitPrice = decimal.Round(unitPrice, 4, MidpointRounding.AwayFromZero);
    }

    public Guid PurchaseOrderId { get; private set; }
    public Guid StockItemId { get; private set; }
    public string ItemLabel { get; private set; } = string.Empty;
    public decimal Quantity { get; private set; }
    public decimal ReceivedQuantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal LineTotal => Quantity * UnitPrice;

    internal void RecordReceipt(decimal qty) => ReceivedQuantity += decimal.Round(qty, 4, MidpointRounding.AwayFromZero);
}

public sealed class PurchaseOrder : AggregateRoot, IAuditable
{
    private readonly List<PurchaseOrderLine> _lines = [];

    private PurchaseOrder()
    {
    }

    public string PoNumber { get; private set; } = string.Empty;
    public Guid VendorId { get; private set; }
    public DateOnly OrderDate { get; private set; }
    public string Currency { get; private set; } = "USD";
    public PurchaseOrderStatus Status { get; private set; } = PurchaseOrderStatus.Draft;
    public DateTimeOffset? ApprovedAt { get; private set; }
    public string? ApprovedBy { get; private set; }

    public IReadOnlyCollection<PurchaseOrderLine> Lines => _lines.AsReadOnly();
    public decimal TotalAmount => _lines.Sum(l => l.LineTotal);

    public static Result<PurchaseOrder> CreateDraft(
        Guid tenantId,
        string poNumber,
        Guid vendorId,
        DateOnly orderDate,
        string currency = "USD")
    {
        if (vendorId == Guid.Empty)
        {
            return Error.Validation("procurement.po.vendor_required", "Vendor is required.");
        }

        var po = new PurchaseOrder
        {
            PoNumber = poNumber.Trim().ToUpperInvariant(),
            VendorId = vendorId,
            OrderDate = orderDate,
            Currency = currency.Trim().ToUpperInvariant(),
            Status = PurchaseOrderStatus.Draft
        };
        po.AssignTenant(tenantId);
        return po;
    }

    public Result AddLine(Guid stockItemId, string itemLabel, decimal quantity, decimal unitPrice)
    {
        if (Status != PurchaseOrderStatus.Draft)
        {
            return Error.Conflict("procurement.po.not_draft", "Only draft purchase orders can be modified.");
        }

        if (stockItemId == Guid.Empty)
        {
            return Error.Validation("procurement.po.item_required", "Stock item is required.");
        }

        if (quantity <= 0m || unitPrice < 0m)
        {
            return Error.Validation("procurement.po.line_invalid", "Quantity must be positive and unit price non-negative.");
        }

        _lines.Add(new PurchaseOrderLine(Id, stockItemId, itemLabel.Trim(), quantity, unitPrice));
        return Result.Success();
    }

    public Result Approve(DateTimeOffset approvedAt, string actor)
    {
        if (Status != PurchaseOrderStatus.Draft)
        {
            return Error.Conflict("procurement.po.already_approved", $"PO {PoNumber} is already {Status}.");
        }

        if (_lines.Count == 0)
        {
            return Error.Validation("procurement.po.no_lines", "Cannot approve a purchase order with no lines.");
        }

        Status = PurchaseOrderStatus.Approved;
        ApprovedAt = approvedAt;
        ApprovedBy = actor;
        return Result.Success();
    }

    public Result ReceiveLine(Guid stockItemId, decimal qty)
    {
        if (Status is not (PurchaseOrderStatus.Approved or PurchaseOrderStatus.PartiallyReceived))
        {
            return Error.Conflict("procurement.po.not_approved", "Purchase order must be approved before receiving goods.");
        }

        var line = _lines.FirstOrDefault(l => l.StockItemId == stockItemId);
        if (line is null)
        {
            return Error.NotFound("procurement.po.line_not_found", "Stock item is not on this purchase order.");
        }

        if (qty <= 0m || line.ReceivedQuantity + qty > line.Quantity)
        {
            return Error.Validation("procurement.po.over_receipt", $"Receipt quantity ({qty:N2}) exceeds remaining open quantity ({line.Quantity - line.ReceivedQuantity:N2}).");
        }

        line.RecordReceipt(qty);
        Status = _lines.All(l => l.ReceivedQuantity >= l.Quantity)
            ? PurchaseOrderStatus.Received
            : PurchaseOrderStatus.PartiallyReceived;

        return Result.Success();
    }
}

public sealed class GoodsReceipt : AggregateRoot, IAuditable
{
    private GoodsReceipt()
    {
    }

    public string ReceiptNumber { get; private set; } = string.Empty;
    public Guid PurchaseOrderId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public Guid StockItemId { get; private set; }
    public decimal QuantityReceived { get; private set; }
    public decimal TotalValue { get; private set; }
    public DateTimeOffset ReceivedAt { get; private set; }

    public static GoodsReceipt Create(
        Guid tenantId,
        string receiptNumber,
        Guid purchaseOrderId,
        Guid warehouseId,
        Guid stockItemId,
        decimal quantityReceived,
        decimal totalValue,
        DateTimeOffset receivedAt)
    {
        var gr = new GoodsReceipt
        {
            ReceiptNumber = receiptNumber.Trim().ToUpperInvariant(),
            PurchaseOrderId = purchaseOrderId,
            WarehouseId = warehouseId,
            StockItemId = stockItemId,
            QuantityReceived = decimal.Round(quantityReceived, 4, MidpointRounding.AwayFromZero),
            TotalValue = decimal.Round(totalValue, 4, MidpointRounding.AwayFromZero),
            ReceivedAt = receivedAt
        };
        gr.AssignTenant(tenantId);
        return gr;
    }
}
