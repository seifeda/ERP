using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Procurement.Domain.Requisitions;

public enum PurchaseRequisitionStatus
{
    Draft = 1,
    Approved = 2,
    Converted = 3,
    Rejected = 4
}

public sealed class PurchaseRequisitionLine : Entity
{
    private PurchaseRequisitionLine() { }

    internal PurchaseRequisitionLine(Guid requisitionId, Guid stockItemId, string itemLabel, decimal quantity, decimal estimatedUnitPrice)
    {
        PurchaseRequisitionId = requisitionId;
        StockItemId = stockItemId;
        ItemLabel = itemLabel.Trim();
        Quantity = decimal.Round(quantity, 4, MidpointRounding.AwayFromZero);
        EstimatedUnitPrice = decimal.Round(estimatedUnitPrice, 4, MidpointRounding.AwayFromZero);
    }

    public Guid PurchaseRequisitionId { get; private set; }
    public Guid StockItemId { get; private set; }
    public string ItemLabel { get; private set; } = string.Empty;
    public decimal Quantity { get; private set; }
    public decimal EstimatedUnitPrice { get; private set; }
    public decimal EstimatedTotal => Quantity * EstimatedUnitPrice;
}

public sealed class PurchaseRequisition : AggregateRoot, IAuditable
{
    private readonly List<PurchaseRequisitionLine> _lines = [];

    private PurchaseRequisition() { }

    public string RequisitionNumber { get; private set; } = string.Empty;
    public string Department { get; private set; } = string.Empty;
    public DateOnly NeededByDate { get; private set; }
    public string? Justification { get; private set; }
    public PurchaseRequisitionStatus Status { get; private set; } = PurchaseRequisitionStatus.Draft;
    public Guid? ConvertedPurchaseOrderId { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }
    public string? ApprovedBy { get; private set; }
    public decimal EstimatedTotal => _lines.Sum(x => x.EstimatedTotal);
    public IReadOnlyCollection<PurchaseRequisitionLine> Lines => _lines.AsReadOnly();

    public static Result<PurchaseRequisition> Create(
        Guid tenantId,
        string requisitionNumber,
        string department,
        DateOnly neededByDate,
        string? justification,
        IEnumerable<(Guid StockItemId, string ItemLabel, decimal Quantity, decimal EstimatedUnitPrice)> lines)
    {
        if (string.IsNullOrWhiteSpace(department))
            return Error.Validation("procurement.req.department_required", "Department is required.");

        var req = new PurchaseRequisition
        {
            RequisitionNumber = requisitionNumber.Trim(),
            Department = department.Trim(),
            NeededByDate = neededByDate,
            Justification = justification?.Trim(),
            Status = PurchaseRequisitionStatus.Draft
        };

        foreach (var l in lines)
        {
            if (l.Quantity <= 0m)
                return Error.Validation("procurement.req.qty_invalid", "Requisition line quantity must be positive.");
            req._lines.Add(new PurchaseRequisitionLine(req.Id, l.StockItemId, l.ItemLabel, l.Quantity, l.EstimatedUnitPrice));
        }

        if (req._lines.Count == 0)
            return Error.Validation("procurement.req.lines_required", "At least one requisition line is required.");

        req.AssignTenant(tenantId);
        return req;
    }

    public Result Approve(DateTimeOffset now, string approvedBy)
    {
        if (Status != PurchaseRequisitionStatus.Draft)
            return Error.Conflict("procurement.req.not_draft", "Only draft requisitions can be approved.");

        Status = PurchaseRequisitionStatus.Approved;
        ApprovedAt = now;
        ApprovedBy = approvedBy;
        return Result.Success();
    }

    public Result MarkConverted(Guid purchaseOrderId)
    {
        if (Status != PurchaseRequisitionStatus.Approved)
            return Error.Conflict("procurement.req.not_approved", "Only approved requisitions can be converted to a purchase order.");

        Status = PurchaseRequisitionStatus.Converted;
        ConvertedPurchaseOrderId = purchaseOrderId;
        return Result.Success();
    }
}
