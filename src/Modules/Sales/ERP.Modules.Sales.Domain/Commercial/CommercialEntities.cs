using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Sales.Domain.Commercial;

public enum QuotationStatus
{
    Draft = 1,
    Sent = 2,
    Converted = 3,
    Expired = 4
}

public sealed class SalesQuotationLine : Entity
{
    private SalesQuotationLine() { }

    internal SalesQuotationLine(Guid quotationId, Guid stockItemId, string itemLabel, decimal quantity, decimal unitPrice, decimal discountPct)
    {
        SalesQuotationId = quotationId;
        StockItemId = stockItemId;
        ItemLabel = itemLabel.Trim();
        Quantity = decimal.Round(quantity, 4, MidpointRounding.AwayFromZero);
        UnitPrice = decimal.Round(unitPrice, 4, MidpointRounding.AwayFromZero);
        DiscountPct = decimal.Round(discountPct, 2, MidpointRounding.AwayFromZero);
    }

    public Guid SalesQuotationId { get; private set; }
    public Guid StockItemId { get; private set; }
    public string ItemLabel { get; private set; } = string.Empty;
    public decimal Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal DiscountPct { get; private set; }
    public decimal LineTotal => decimal.Round(Quantity * UnitPrice * (1m - DiscountPct / 100m), 2, MidpointRounding.AwayFromZero);
}

public sealed class SalesQuotation : AggregateRoot, IAuditable
{
    private readonly List<SalesQuotationLine> _lines = [];

    private SalesQuotation() { }

    public string QuoteNumber { get; private set; } = string.Empty;
    public Guid CustomerId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public DateOnly ValidUntil { get; private set; }
    public string Currency { get; private set; } = "USD";
    public QuotationStatus Status { get; private set; } = QuotationStatus.Draft;
    public Guid? ConvertedSalesOrderId { get; private set; }
    public decimal TotalAmount => _lines.Sum(x => x.LineTotal);
    public IReadOnlyCollection<SalesQuotationLine> Lines => _lines.AsReadOnly();

    public static Result<SalesQuotation> Create(
        Guid tenantId,
        string quoteNumber,
        Guid customerId,
        Guid warehouseId,
        DateOnly validUntil,
        string currency,
        IEnumerable<(Guid StockItemId, string ItemLabel, decimal Quantity, decimal UnitPrice, decimal DiscountPct)> lines)
    {
        if (customerId == Guid.Empty)
            return Error.Validation("sales.quote.customer_required", "Customer is required.");
        if (warehouseId == Guid.Empty)
            return Error.Validation("sales.quote.warehouse_required", "Warehouse is required.");

        var q = new SalesQuotation
        {
            QuoteNumber = quoteNumber.Trim(),
            CustomerId = customerId,
            WarehouseId = warehouseId,
            ValidUntil = validUntil,
            Currency = currency.Trim().ToUpperInvariant(),
            Status = QuotationStatus.Draft
        };

        foreach (var l in lines)
        {
            if (l.Quantity <= 0m) return Error.Validation("sales.quote.qty_invalid", "Line quantity must be positive.");
            if (l.DiscountPct < 0m || l.DiscountPct > 100m) return Error.Validation("sales.quote.discount_invalid", "Discount must be between 0% and 100%.");
            q._lines.Add(new SalesQuotationLine(q.Id, l.StockItemId, l.ItemLabel, l.Quantity, l.UnitPrice, l.DiscountPct));
        }

        if (q._lines.Count == 0)
            return Error.Validation("sales.quote.lines_required", "At least one quote line is required.");

        q.AssignTenant(tenantId);
        return q;
    }

    public Result MarkConverted(Guid salesOrderId, DateOnly today)
    {
        if (Status == QuotationStatus.Converted)
            return Error.Conflict("sales.quote.already_converted", "Quotation has already been converted to a sales order.");
        if (ValidUntil < today)
        {
            Status = QuotationStatus.Expired;
            return Error.Conflict("sales.quote.expired", "Quotation has expired.");
        }

        Status = QuotationStatus.Converted;
        ConvertedSalesOrderId = salesOrderId;
        return Result.Success();
    }
}

public enum RmaStatus
{
    Requested = 1,
    Approved = 2,
    Credited = 3,
    Rejected = 4
}

public sealed class ReturnAuthorization : AggregateRoot, IAuditable
{
    private ReturnAuthorization() { }

    public string RmaNumber { get; private set; } = string.Empty;
    public Guid SalesOrderId { get; private set; }
    public Guid CustomerId { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public decimal CreditAmount { get; private set; }
    public string Currency { get; private set; } = "USD";
    public RmaStatus Status { get; private set; } = RmaStatus.Requested;
    public Guid? FinanceCreditInvoiceId { get; private set; }

    public static Result<ReturnAuthorization> Create(
        Guid tenantId,
        string rmaNumber,
        Guid salesOrderId,
        Guid customerId,
        string reason,
        decimal creditAmount,
        string currency)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return Error.Validation("sales.rma.reason_required", "Return reason is required.");
        if (creditAmount <= 0m)
            return Error.Validation("sales.rma.amount_invalid", "Credit amount must be positive.");

        var rma = new ReturnAuthorization
        {
            RmaNumber = rmaNumber.Trim(),
            SalesOrderId = salesOrderId,
            CustomerId = customerId,
            Reason = reason.Trim(),
            CreditAmount = decimal.Round(creditAmount, 2, MidpointRounding.AwayFromZero),
            Currency = currency.Trim().ToUpperInvariant(),
            Status = RmaStatus.Requested
        };
        rma.AssignTenant(tenantId);
        return rma;
    }

    public Result ApproveAndCredit(Guid? financeCreditInvoiceId)
    {
        if (Status != RmaStatus.Requested)
            return Error.Conflict("sales.rma.not_requested", "Only requested RMAs can be approved and credited.");

        Status = RmaStatus.Credited;
        FinanceCreditInvoiceId = financeCreditInvoiceId;
        return Result.Success();
    }
}
