using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.SupplyChain.Domain.Logistics;

public sealed class SupplierScorecard : AggregateRoot, IAuditable
{
    private SupplierScorecard() { }

    public string VendorCode { get; private set; } = string.Empty;
    public string VendorName { get; private set; } = string.Empty;
    public string PeriodLabel { get; private set; } = string.Empty;
    public decimal OnTimeDeliveryPct { get; private set; }
    public decimal QualityPassRatePct { get; private set; }
    public int AverageLeadTimeDays { get; private set; }
    public decimal CompositeScore => decimal.Round((OnTimeDeliveryPct * 0.5m) + (QualityPassRatePct * 0.5m), 2, MidpointRounding.AwayFromZero);

    public static Result<SupplierScorecard> Create(
        Guid tenantId,
        string vendorCode,
        string vendorName,
        string periodLabel,
        decimal onTimeDeliveryPct,
        decimal qualityPassRatePct,
        int averageLeadTimeDays)
    {
        if (string.IsNullOrWhiteSpace(vendorCode)) return Error.Validation("supplychain.scorecard.code_required", "Vendor code is required.");
        if (string.IsNullOrWhiteSpace(vendorName)) return Error.Validation("supplychain.scorecard.name_required", "Vendor name is required.");
        if (onTimeDeliveryPct < 0m || onTimeDeliveryPct > 100m || qualityPassRatePct < 0m || qualityPassRatePct > 100m)
            return Error.Validation("supplychain.scorecard.pct_invalid", "Percentages must be between 0 and 100.");
        if (averageLeadTimeDays < 0)
            return Error.Validation("supplychain.scorecard.leadtime_invalid", "Lead time days cannot be negative.");

        var entity = new SupplierScorecard
        {
            VendorCode = vendorCode.Trim().ToUpperInvariant(),
            VendorName = vendorName.Trim(),
            PeriodLabel = periodLabel.Trim(),
            OnTimeDeliveryPct = decimal.Round(onTimeDeliveryPct, 2, MidpointRounding.AwayFromZero),
            QualityPassRatePct = decimal.Round(qualityPassRatePct, 2, MidpointRounding.AwayFromZero),
            AverageLeadTimeDays = averageLeadTimeDays
        };
        entity.AssignTenant(tenantId);
        return entity;
    }
}
