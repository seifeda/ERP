using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Assets.Domain.FixedAssets;

public enum AssetStatus { Active = 1, Disposed = 2 }

public sealed class FixedAsset : AggregateRoot, IAuditable
{
    private FixedAsset() { }

    public string AssetTag { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string Category { get; private set; } = string.Empty;
    public decimal AcquisitionCost { get; private set; }
    public decimal SalvageValue { get; private set; }
    public int UsefulLifeMonths { get; private set; }
    public decimal AccumulatedDepreciation { get; private set; }
    public DateOnly AcquiredAt { get; private set; }
    public AssetStatus Status { get; private set; } = AssetStatus.Active;

    public decimal NetBookValue => AcquisitionCost - AccumulatedDepreciation;

    public static Result<FixedAsset> Acquire(
        Guid tenantId,
        string assetTag,
        string name,
        string category,
        decimal acquisitionCost,
        decimal salvageValue,
        int usefulLifeMonths,
        DateOnly acquiredAt)
    {
        if (string.IsNullOrWhiteSpace(assetTag) || string.IsNullOrWhiteSpace(name) || acquisitionCost <= 0m || usefulLifeMonths <= 0)
            return Error.Validation("assets.asset.invalid", "Asset tag, name, positive cost, and useful life are required.");

        if (salvageValue < 0m || salvageValue > acquisitionCost)
            return Error.Validation("assets.asset.salvage_invalid", "Salvage value must be between 0 and acquisition cost.");

        var a = new FixedAsset
        {
            AssetTag = assetTag.Trim().ToUpperInvariant(),
            Name = name.Trim(),
            Category = string.IsNullOrWhiteSpace(category) ? "Equipment" : category.Trim(),
            AcquisitionCost = decimal.Round(acquisitionCost, 4),
            SalvageValue = decimal.Round(salvageValue, 4),
            UsefulLifeMonths = usefulLifeMonths,
            AcquiredAt = acquiredAt,
            Status = AssetStatus.Active
        };
        a.AssignTenant(tenantId);
        return a;
    }

    public decimal DepreciateOneMonth()
    {
        if (Status != AssetStatus.Active) return 0m;
        var depreciable = AcquisitionCost - SalvageValue;
        var remaining = depreciable - AccumulatedDepreciation;
        if (remaining <= 0m) return 0m;

        var monthly = decimal.Round(depreciable / UsefulLifeMonths, 4, MidpointRounding.AwayFromZero);
        var charge = Math.Min(monthly, remaining);
        AccumulatedDepreciation += charge;
        return charge;
    }

    public Result<decimal> Dispose(decimal proceeds)
    {
        if (Status == AssetStatus.Disposed)
            return Error.Conflict("assets.asset.already_disposed", "Asset is already disposed.");
        if (proceeds < 0m)
            return Error.Validation("assets.asset.proceeds_invalid", "Disposal proceeds cannot be negative.");

        var gainOrLoss = decimal.Round(proceeds - NetBookValue, 2, MidpointRounding.AwayFromZero);
        Status = AssetStatus.Disposed;
        return gainOrLoss;
    }
}

public enum MaintenanceStatus { Scheduled = 1, Completed = 2 }

public sealed class MaintenanceWorkOrder : AggregateRoot, IAuditable
{
    private MaintenanceWorkOrder() { }

    public string WorkOrderNumber { get; private set; } = string.Empty;
    public Guid AssetId { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public DateOnly ScheduledDate { get; private set; }
    public decimal EstimatedCost { get; private set; }
    public MaintenanceStatus Status { get; private set; } = MaintenanceStatus.Scheduled;

    public static Result<MaintenanceWorkOrder> Create(Guid tenantId, string number, Guid assetId, string description, DateOnly scheduledDate, decimal estimatedCost)
    {
        if (assetId == Guid.Empty || string.IsNullOrWhiteSpace(description))
            return Error.Validation("assets.maint.invalid", "Asset and description are required.");
        if (estimatedCost < 0m)
            return Error.Validation("assets.maint.cost_invalid", "Estimated cost cannot be negative.");

        var entity = new MaintenanceWorkOrder
        {
            WorkOrderNumber = number.Trim(),
            AssetId = assetId,
            Description = description.Trim(),
            ScheduledDate = scheduledDate,
            EstimatedCost = decimal.Round(estimatedCost, 2, MidpointRounding.AwayFromZero),
            Status = MaintenanceStatus.Scheduled
        };
        entity.AssignTenant(tenantId);
        return entity;
    }

    public void Complete() => Status = MaintenanceStatus.Completed;
}
