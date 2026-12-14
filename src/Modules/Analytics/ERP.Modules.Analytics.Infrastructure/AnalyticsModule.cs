using ERP.BuildingBlocks;
using ERP.BuildingBlocks.Modules;
using ERP.BuildingBlocks.Persistence;
using ERP.BuildingBlocks.Web;
using ERP.Modules.Analytics.Application.Metrics;
using ERP.Modules.Analytics.Contracts;
using ERP.Modules.Analytics.Domain.Metrics;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Modules;
using ERP.SharedKernel.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.Modules.Analytics.Infrastructure;

public sealed class AnalyticsDbContext(
    DbContextOptions<AnalyticsDbContext> options,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ModuleDbContext(options, tenantContext, currentUser, clock), IAnalyticsDbContext
{
    protected override string Schema => "analytics";
    public DbSet<KpiSnapshot> KpiSnapshots => Set<KpiSnapshot>();
    public DbSet<KpiAlertRule> KpiAlertRules => Set<KpiAlertRule>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<KpiSnapshot>(b =>
        {
            b.ToTable("kpi_snapshots");
            b.HasKey(x => x.Id);
            b.Property(x => x.MetricKey).HasMaxLength(80).IsRequired();
            b.Property(x => x.Category).HasMaxLength(60).IsRequired();
            b.Property(x => x.Unit).HasMaxLength(16).IsRequired();
            b.Property(x => x.Value).HasPrecision(19, 4);
        });
        modelBuilder.Entity<KpiAlertRule>(b =>
        {
            b.ToTable("kpi_alert_rules"); b.HasKey(x => x.Id);
            b.Property(x => x.MetricKey).HasMaxLength(80).IsRequired();
            b.Property(x => x.MinThreshold).HasPrecision(19, 4);
            b.Property(x => x.MaxThreshold).HasPrecision(19, 4);
            b.Property(x => x.Severity).HasMaxLength(32).IsRequired();
        });
    }
}

public sealed class AnalyticsModule : IModule
{
    public ModuleDescriptor Descriptor { get; } = new(
        Name: "Analytics",
        Schema: "analytics",
        BasePath: "/analytics",
        Icon: "layers",
        Order: 89,
        Navigation:
        [
            new("Executive KPIs", "/analytics/dashboard", AnalyticsPermissions.DashboardsRead),
            new("KPI alerts & exports", "/analytics/alerts", AnalyticsPermissions.DashboardsRead)
        ]);

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<AnalyticsDbContext>(configuration, "analytics");
        services.AddScoped<IAnalyticsDbContext>(sp => sp.GetRequiredService<AnalyticsDbContext>());
        services.AddScoped<IRequestHandler<RecordKpiCommand, Result<KpiDto>>, RecordKpiHandler>();
        services.AddScoped<IRequestHandler<GetKpisQuery, Result<IReadOnlyList<KpiDto>>>, GetKpisHandler>();
        services.AddScoped<IRequestHandler<CreateKpiAlertRuleCommand, Result<KpiAlertRuleDto>>, CreateKpiAlertRuleHandler>();
        services.AddScoped<IRequestHandler<GetKpiAlertRulesQuery, Result<IReadOnlyList<KpiAlertRuleDto>>>, GetKpiAlertRulesHandler>();
        services.AddScoped<IRequestHandler<EvaluateKpiAlertsQuery, Result<IReadOnlyList<TriggeredKpiAlertDto>>>, EvaluateKpiAlertsHandler>();
        services.AddScoped<IRequestHandler<ExportKpisCsvQuery, Result<string>>, ExportKpisCsvHandler>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/analytics").WithTags("Analytics");
        group.MapGet("/kpis", async (ISender sender, CancellationToken ct) => (await sender.Send(new GetKpisQuery(), ct)).ToHttpResult())
            .RequirePermission(AnalyticsPermissions.DashboardsRead);
        group.MapPost("/kpis", async (RecordKpiCommand cmd, ISender sender, CancellationToken ct) => (await sender.Send(cmd, ct)).ToCreatedHttpResult(d => $"/api/v1/analytics/kpis/{d.Id}"))
            .RequirePermission(AnalyticsPermissions.ReportsExecute);
        group.MapGet("/kpis/export.csv", async (ISender sender, CancellationToken ct) =>
        {
            var res = await sender.Send(new ExportKpisCsvQuery(), ct);
            return res.IsSuccess
                ? Results.File(System.Text.Encoding.UTF8.GetBytes(res.Value), "text/csv", "erp-kpis.csv")
                : res.ToHttpResult();
        }).RequirePermission(AnalyticsPermissions.DashboardsRead);
        group.MapGet("/alerts", async (ISender sender, CancellationToken ct) => (await sender.Send(new GetKpiAlertRulesQuery(), ct)).ToHttpResult())
            .RequirePermission(AnalyticsPermissions.DashboardsRead);
        group.MapPost("/alerts", async (CreateKpiAlertRuleCommand cmd, ISender sender, CancellationToken ct) => (await sender.Send(cmd, ct)).ToCreatedHttpResult(d => $"/api/v1/analytics/alerts/{d.Id}"))
            .RequirePermission(AnalyticsPermissions.ReportsExecute);
        group.MapGet("/alerts/evaluate", async (ISender sender, CancellationToken ct) => (await sender.Send(new EvaluateKpiAlertsQuery(), ct)).ToHttpResult())
            .RequirePermission(AnalyticsPermissions.DashboardsRead);
    }
}
