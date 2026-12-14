using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Manufacturing.Domain.Production;

public sealed class ShopFloorLog : AggregateRoot, IAuditable
{
    private ShopFloorLog() { }

    public Guid ProductionOrderId { get; private set; }
    public Guid? WorkCenterId { get; private set; }
    public string OperatorName { get; private set; } = string.Empty;
    public decimal LaborHours { get; private set; }
    public decimal MachineHours { get; private set; }
    public string? Notes { get; private set; }
    public DateTimeOffset LoggedAt { get; private set; }

    public static Result<ShopFloorLog> Create(
        Guid tenantId,
        Guid productionOrderId,
        Guid? workCenterId,
        string operatorName,
        decimal laborHours,
        decimal machineHours,
        string? notes,
        DateTimeOffset now)
    {
        if (productionOrderId == Guid.Empty)
            return Error.Validation("manufacturing.shopfloor.order_required", "Production order is required.");
        if (string.IsNullOrWhiteSpace(operatorName))
            return Error.Validation("manufacturing.shopfloor.operator_required", "Operator name is required.");
        if (laborHours < 0m || machineHours < 0m || (laborHours == 0m && machineHours == 0m))
            return Error.Validation("manufacturing.shopfloor.hours_invalid", "Record at least positive labor or machine hours.");

        var entity = new ShopFloorLog
        {
            ProductionOrderId = productionOrderId,
            WorkCenterId = workCenterId,
            OperatorName = operatorName.Trim(),
            LaborHours = decimal.Round(laborHours, 2, MidpointRounding.AwayFromZero),
            MachineHours = decimal.Round(machineHours, 2, MidpointRounding.AwayFromZero),
            Notes = notes?.Trim(),
            LoggedAt = now
        };
        entity.AssignTenant(tenantId);
        return entity;
    }
}
