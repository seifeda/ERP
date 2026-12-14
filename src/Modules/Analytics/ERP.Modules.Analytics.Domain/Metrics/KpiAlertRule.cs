using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Analytics.Domain.Metrics;

public sealed class KpiAlertRule : AggregateRoot, IAuditable
{
    private KpiAlertRule() { }

    public string MetricKey { get; private set; } = string.Empty;
    public decimal? MinThreshold { get; private set; }
    public decimal? MaxThreshold { get; private set; }
    public string Severity { get; private set; } = "Warning";
    public bool IsActive { get; private set; } = true;

    public static Result<KpiAlertRule> Create(Guid tenantId, string metricKey, decimal? minThreshold, decimal? maxThreshold, string severity = "Warning")
    {
        if (string.IsNullOrWhiteSpace(metricKey))
            return Error.Validation("analytics.alert.metric_required", "Metric key is required.");
        if (!minThreshold.HasValue && !maxThreshold.HasValue)
            return Error.Validation("analytics.alert.threshold_required", "Provide at least a min or max threshold.");

        var rule = new KpiAlertRule
        {
            MetricKey = metricKey.Trim().ToLowerInvariant(),
            MinThreshold = minThreshold,
            MaxThreshold = maxThreshold,
            Severity = string.IsNullOrWhiteSpace(severity) ? "Warning" : severity.Trim(),
            IsActive = true
        };
        rule.AssignTenant(tenantId);
        return rule;
    }

    public bool IsBreached(decimal value) =>
        (MinThreshold.HasValue && value < MinThreshold.Value) || (MaxThreshold.HasValue && value > MaxThreshold.Value);
}
