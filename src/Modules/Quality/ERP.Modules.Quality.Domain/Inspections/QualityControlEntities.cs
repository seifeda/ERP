using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Quality.Domain.Inspections;

public sealed class InspectionPlan : AggregateRoot, IAuditable
{
    private InspectionPlan() { }

    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public InspectionStage Stage { get; private set; }
    public string ChecklistCriteria { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;

    public static Result<InspectionPlan> Create(Guid tenantId, string code, string name, InspectionStage stage, string checklistCriteria)
    {
        if (string.IsNullOrWhiteSpace(code)) return Error.Validation("quality.plan.code_required", "Plan code is required.");
        if (string.IsNullOrWhiteSpace(name)) return Error.Validation("quality.plan.name_required", "Plan name is required.");
        if (string.IsNullOrWhiteSpace(checklistCriteria)) return Error.Validation("quality.plan.criteria_required", "Checklist criteria are required.");

        var entity = new InspectionPlan
        {
            Code = code.Trim().ToUpperInvariant(),
            Name = name.Trim(),
            Stage = stage,
            ChecklistCriteria = checklistCriteria.Trim(),
            IsActive = true
        };
        entity.AssignTenant(tenantId);
        return entity;
    }
}

public sealed class CalibrationRecord : AggregateRoot, IAuditable
{
    private CalibrationRecord() { }

    public string EquipmentCode { get; private set; } = string.Empty;
    public string EquipmentName { get; private set; } = string.Empty;
    public DateOnly LastCalibratedDate { get; private set; }
    public DateOnly NextDueDate { get; private set; }
    public string? CertificateNumber { get; private set; }

    public static Result<CalibrationRecord> Create(
        Guid tenantId,
        string equipmentCode,
        string equipmentName,
        DateOnly lastCalibratedDate,
        DateOnly nextDueDate,
        string? certificateNumber = null)
    {
        if (string.IsNullOrWhiteSpace(equipmentCode)) return Error.Validation("quality.cal.code_required", "Equipment code is required.");
        if (string.IsNullOrWhiteSpace(equipmentName)) return Error.Validation("quality.cal.name_required", "Equipment name is required.");
        if (nextDueDate <= lastCalibratedDate) return Error.Validation("quality.cal.due_invalid", "Next due date must be after last calibrated date.");

        var entity = new CalibrationRecord
        {
            EquipmentCode = equipmentCode.Trim().ToUpperInvariant(),
            EquipmentName = equipmentName.Trim(),
            LastCalibratedDate = lastCalibratedDate,
            NextDueDate = nextDueDate,
            CertificateNumber = certificateNumber?.Trim()
        };
        entity.AssignTenant(tenantId);
        return entity;
    }
}
