using ERP.SharedKernel.Primitives;

namespace ERP.Modules.Analytics.Domain.Metrics;

public sealed class KpiSnapshot : AggregateRoot
{
    private KpiSnapshot() { }

    public string MetricKey { get; private set; } = string.Empty;
    public string Category { get; private set; } = string.Empty;
    public decimal Value { get; private set; }
    public string Unit { get; private set; } = "USD";
    public DateTimeOffset CapturedAt { get; private set; }

    public static KpiSnapshot Capture(Guid tenantId, string metricKey, string category, decimal value, string unit, DateTimeOffset capturedAt)
    {
        var k = new KpiSnapshot
        {
            MetricKey = metricKey.Trim().ToLowerInvariant(),
            Category = category.Trim(),
            Value = decimal.Round(value, 4),
            Unit = unit.Trim(),
            CapturedAt = capturedAt
        };
        k.AssignTenant(tenantId);
        return k;
    }
}
