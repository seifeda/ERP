using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Quality.Domain.Inspections;

public enum InspectionStage { Incoming = 1, InProcess = 2, Final = 3 }
public enum InspectionResult { Passed = 1, Failed = 2 }
public enum NcrStatus { Open = 0, CapaInProgress = 1, Closed = 2 }

public sealed class QualityInspection : AggregateRoot, IAuditable
{
    private QualityInspection() { }

    public string InspectionNumber { get; private set; } = string.Empty;
    public Guid StockItemId { get; private set; }
    public string ItemLabel { get; private set; } = string.Empty;
    public InspectionStage Stage { get; private set; }
    public string ReferenceNumber { get; private set; } = string.Empty;
    public InspectionResult Result { get; private set; }
    public string? Notes { get; private set; }
    public DateTimeOffset InspectedAt { get; private set; }

    public static Result<QualityInspection> Record(
        Guid tenantId,
        string inspectionNumber,
        Guid stockItemId,
        string itemLabel,
        InspectionStage stage,
        string referenceNumber,
        InspectionResult result,
        DateTimeOffset inspectedAt,
        string? notes = null)
    {
        if (stockItemId == Guid.Empty || string.IsNullOrWhiteSpace(referenceNumber))
        {
            return Error.Validation("quality.inspection.invalid", "Stock item and reference number are required.");
        }

        var ins = new QualityInspection
        {
            InspectionNumber = inspectionNumber.Trim().ToUpperInvariant(),
            StockItemId = stockItemId,
            ItemLabel = itemLabel.Trim(),
            Stage = stage,
            ReferenceNumber = referenceNumber.Trim(),
            Result = result,
            Notes = notes?.Trim(),
            InspectedAt = inspectedAt
        };
        ins.AssignTenant(tenantId);
        return ins;
    }
}

public sealed class NonConformanceReport : AggregateRoot, IAuditable
{
    private NonConformanceReport() { }

    public string NcrNumber { get; private set; } = string.Empty;
    public Guid InspectionId { get; private set; }
    public string DefectCode { get; private set; } = string.Empty;
    public string Severity { get; private set; } = "Major";
    public string? RootCause { get; private set; }
    public string? CorrectiveAction { get; private set; }
    public NcrStatus Status { get; private set; } = NcrStatus.Open;
    public DateTimeOffset? ClosedAt { get; private set; }

    public static Result<NonConformanceReport> Open(
        Guid tenantId,
        string ncrNumber,
        Guid inspectionId,
        string defectCode,
        string severity)
    {
        if (string.IsNullOrWhiteSpace(defectCode))
        {
            return Error.Validation("quality.ncr.defect_required", "Defect code is required.");
        }

        var ncr = new NonConformanceReport
        {
            NcrNumber = ncrNumber.Trim().ToUpperInvariant(),
            InspectionId = inspectionId,
            DefectCode = defectCode.Trim().ToUpperInvariant(),
            Severity = string.IsNullOrWhiteSpace(severity) ? "Major" : severity.Trim(),
            Status = NcrStatus.Open
        };
        ncr.AssignTenant(tenantId);
        return ncr;
    }

    public Result CloseCapa(string rootCause, string correctiveAction, DateTimeOffset closedAt)
    {
        if (Status == NcrStatus.Closed)
        {
            return Error.Conflict("quality.ncr.already_closed", "NCR is already closed.");
        }

        if (string.IsNullOrWhiteSpace(rootCause) || string.IsNullOrWhiteSpace(correctiveAction))
        {
            return Error.Validation("quality.capa.details_required", "Root cause and corrective action are required.");
        }

        RootCause = rootCause.Trim();
        CorrectiveAction = correctiveAction.Trim();
        Status = NcrStatus.Closed;
        ClosedAt = closedAt;
        return ERP.SharedKernel.Results.Result.Success();
    }
}
