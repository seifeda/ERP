using System.Globalization;
using System.Text;
using ERP.Modules.Analytics.Domain.Metrics;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Analytics.Application.Metrics;

public sealed record KpiAlertRuleDto(Guid Id, string MetricKey, decimal? MinThreshold, decimal? MaxThreshold, string Severity, bool IsActive);
public sealed record TriggeredKpiAlertDto(Guid RuleId, string MetricKey, decimal LatestValue, decimal? MinThreshold, decimal? MaxThreshold, string Severity, DateTimeOffset CapturedAt);

public sealed record CreateKpiAlertRuleCommand(string MetricKey, decimal? MinThreshold, decimal? MaxThreshold, string Severity = "Warning") : ICommand<KpiAlertRuleDto>;
public sealed class CreateKpiAlertRuleHandler(IAnalyticsDbContext db, ITenantContext tenantContext) : IRequestHandler<CreateKpiAlertRuleCommand, Result<KpiAlertRuleDto>>
{
    public async Task<Result<KpiAlertRuleDto>> Handle(CreateKpiAlertRuleCommand request, CancellationToken ct)
    {
        var created = KpiAlertRule.Create(tenantContext.TenantId, request.MetricKey, request.MinThreshold, request.MaxThreshold, request.Severity);
        if (created.IsFailure) return created.Error;

        db.KpiAlertRules.Add(created.Value);
        await db.SaveChangesAsync(ct);
        var r = created.Value;
        return new KpiAlertRuleDto(r.Id, r.MetricKey, r.MinThreshold, r.MaxThreshold, r.Severity, r.IsActive);
    }
}

public sealed record GetKpiAlertRulesQuery : IQuery<IReadOnlyList<KpiAlertRuleDto>>;
public sealed class GetKpiAlertRulesHandler(IAnalyticsDbContext db) : IRequestHandler<GetKpiAlertRulesQuery, Result<IReadOnlyList<KpiAlertRuleDto>>>
{
    public async Task<Result<IReadOnlyList<KpiAlertRuleDto>>> Handle(GetKpiAlertRulesQuery request, CancellationToken ct) =>
        await db.KpiAlertRules.AsNoTracking().OrderBy(x => x.MetricKey)
            .Select(r => new KpiAlertRuleDto(r.Id, r.MetricKey, r.MinThreshold, r.MaxThreshold, r.Severity, r.IsActive))
            .ToListAsync(ct);
}

public sealed record EvaluateKpiAlertsQuery : IQuery<IReadOnlyList<TriggeredKpiAlertDto>>;
public sealed class EvaluateKpiAlertsHandler(IAnalyticsDbContext db) : IRequestHandler<EvaluateKpiAlertsQuery, Result<IReadOnlyList<TriggeredKpiAlertDto>>>
{
    public async Task<Result<IReadOnlyList<TriggeredKpiAlertDto>>> Handle(EvaluateKpiAlertsQuery request, CancellationToken ct)
    {
        var rules = await db.KpiAlertRules.AsNoTracking().Where(r => r.IsActive).ToListAsync(ct);
        if (rules.Count == 0) return Array.Empty<TriggeredKpiAlertDto>();

        var snapshots = await db.KpiSnapshots.AsNoTracking().OrderByDescending(k => k.CapturedAt).Take(500).ToListAsync(ct);
        var latestByKey = snapshots
            .GroupBy(k => k.MetricKey, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var triggered = new List<TriggeredKpiAlertDto>();
        foreach (var rule in rules)
        {
            if (latestByKey.TryGetValue(rule.MetricKey, out var snap) && rule.IsBreached(snap.Value))
            {
                triggered.Add(new TriggeredKpiAlertDto(rule.Id, rule.MetricKey, snap.Value, rule.MinThreshold, rule.MaxThreshold, rule.Severity, snap.CapturedAt));
            }
        }

        return triggered;
    }
}

public sealed record ExportKpisCsvQuery : IQuery<string>;
public sealed class ExportKpisCsvHandler(IAnalyticsDbContext db) : IRequestHandler<ExportKpisCsvQuery, Result<string>>
{
    public async Task<Result<string>> Handle(ExportKpisCsvQuery request, CancellationToken ct)
    {
        var items = await db.KpiSnapshots.AsNoTracking().OrderByDescending(x => x.CapturedAt).Take(500).ToListAsync(ct);
        var sb = new StringBuilder();
        sb.AppendLine("MetricKey,Category,Value,Unit,CapturedAt");
        foreach (var k in items)
        {
            sb.Append(CultureInfo.InvariantCulture, $"\"{k.MetricKey.Replace("\"", "\"\"")}\",\"{k.Category.Replace("\"", "\"\"")}\",{k.Value},{k.Unit},{k.CapturedAt:O}\n");
        }
        return sb.ToString();
    }
}
