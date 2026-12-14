using ERP.SharedKernel.Primitives;

namespace ERP.Modules.Procurement.Domain.Orders;

public enum SupplierInvoiceMatchStatus
{
    Matched = 1,
    Exception = 2
}

public sealed class SupplierInvoiceLine : Entity
{
    private SupplierInvoiceLine() { }

    internal SupplierInvoiceLine(Guid supplierInvoiceId, Guid purchaseOrderLineId, string itemLabel,
        decimal quantity, decimal unitPrice, decimal receivedQuantityAvailable, decimal expectedUnitPrice)
    {
        SupplierInvoiceId = supplierInvoiceId;
        PurchaseOrderLineId = purchaseOrderLineId;
        ItemLabel = itemLabel;
        Quantity = decimal.Round(quantity, 4, MidpointRounding.AwayFromZero);
        UnitPrice = decimal.Round(unitPrice, 4, MidpointRounding.AwayFromZero);
        ReceivedQuantityAvailable = decimal.Round(receivedQuantityAvailable, 4, MidpointRounding.AwayFromZero);
        ExpectedUnitPrice = decimal.Round(expectedUnitPrice, 4, MidpointRounding.AwayFromZero);
    }

    public Guid SupplierInvoiceId { get; private set; }
    public Guid PurchaseOrderLineId { get; private set; }
    public string ItemLabel { get; private set; } = string.Empty;
    public decimal Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal ReceivedQuantityAvailable { get; private set; }
    public decimal ExpectedUnitPrice { get; private set; }
    public decimal LineTotal => Quantity * UnitPrice;
    public bool IsMatched => Quantity <= ReceivedQuantityAvailable && Math.Abs(UnitPrice - ExpectedUnitPrice) <= 0.01m;
}

public sealed class SupplierInvoice : AggregateRoot, IAuditable
{
    private readonly List<SupplierInvoiceLine> _lines = [];

    private SupplierInvoice() { }

    public Guid PurchaseOrderId { get; private set; }
    public Guid VendorId { get; private set; }
    public string InvoiceNumber { get; private set; } = string.Empty;
    public DateOnly InvoiceDate { get; private set; }
    public string Currency { get; private set; } = "USD";
    public SupplierInvoiceMatchStatus MatchStatus { get; private set; }
    public decimal TotalAmount => _lines.Sum(x => x.LineTotal);
    public IReadOnlyCollection<SupplierInvoiceLine> Lines => _lines.AsReadOnly();

    public static SupplierInvoice Create(Guid tenantId, Guid purchaseOrderId, Guid vendorId,
        string invoiceNumber, DateOnly invoiceDate, string currency,
        IEnumerable<(Guid PurchaseOrderLineId, string ItemLabel, decimal Quantity, decimal UnitPrice,
            decimal ReceivedQuantityAvailable, decimal ExpectedUnitPrice)> lines)
    {
        var invoice = new SupplierInvoice
        {
            PurchaseOrderId = purchaseOrderId,
            VendorId = vendorId,
            InvoiceNumber = invoiceNumber.Trim(),
            InvoiceDate = invoiceDate,
            Currency = currency.Trim().ToUpperInvariant()
        };

        foreach (var line in lines)
        {
            invoice._lines.Add(new SupplierInvoiceLine(invoice.Id, line.PurchaseOrderLineId, line.ItemLabel,
                line.Quantity, line.UnitPrice, line.ReceivedQuantityAvailable, line.ExpectedUnitPrice));
        }

        invoice.MatchStatus = invoice._lines.Count > 0 && invoice._lines.All(x => x.IsMatched)
            ? SupplierInvoiceMatchStatus.Matched
            : SupplierInvoiceMatchStatus.Exception;
        invoice.AssignTenant(tenantId);
        return invoice;
    }
}
