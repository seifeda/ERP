using ERP.Modules.Analytics.Domain.Metrics;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Analytics.Application.Metrics;

public interface IAnalyticsDbContext
{
    DbSet<KpiSnapshot> KpiSnapshots { get; }
    DbSet<KpiAlertRule> KpiAlertRules { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public sealed record KpiDto(Guid Id, string MetricKey, string Category, decimal Value, string Unit, DateTimeOffset CapturedAt);

public sealed record RecordKpiCommand(string MetricKey, string Category, decimal Value, string Unit = "USD") : ICommand<KpiDto>;
public sealed class RecordKpiHandler(IAnalyticsDbContext db, ITenantContext tenantContext, IDateTimeProvider clock)
    : IRequestHandler<RecordKpiCommand, Result<KpiDto>>
{
    public async Task<Result<KpiDto>> Handle(RecordKpiCommand request, CancellationToken ct)
    {
        var k = KpiSnapshot.Capture(tenantContext.TenantId, request.MetricKey, request.Category, request.Value, request.Unit, clock.UtcNow);
        db.KpiSnapshots.Add(k);
        await db.SaveChangesAsync(ct);
        return new KpiDto(k.Id, k.MetricKey, k.Category, k.Value, k.Unit, k.CapturedAt);
    }
}

public sealed record GetKpisQuery : IQuery<IReadOnlyList<KpiDto>>;
public sealed class GetKpisHandler(IAnalyticsDbContext db) : IRequestHandler<GetKpisQuery, Result<IReadOnlyList<KpiDto>>>
{
    public async Task<Result<IReadOnlyList<KpiDto>>> Handle(GetKpisQuery request, CancellationToken ct) =>
        await db.KpiSnapshots.AsNoTracking().OrderByDescending(k => k.CapturedAt).Take(100)
            .Select(k => new KpiDto(k.Id, k.MetricKey, k.Category, k.Value, k.Unit, k.CapturedAt))
            .ToListAsync(ct);
}
