using ERP.BuildingBlocks;
using ERP.BuildingBlocks.Modules;
using ERP.BuildingBlocks.Persistence;
using ERP.BuildingBlocks.Web;
using ERP.Modules.Compliance.Application.Governance;
using ERP.Modules.Compliance.Contracts;
using ERP.Modules.Compliance.Domain.Governance;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Modules;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.Modules.Compliance.Infrastructure;

public sealed class ComplianceDbContext(
    DbContextOptions<ComplianceDbContext> options,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ModuleDbContext(options, tenantContext, currentUser, clock), IComplianceDbContext
{
    protected override string Schema => "compliance";
    public DbSet<RiskItem> Risks => Set<RiskItem>();
    public DbSet<SodRule> SodRules => Set<SodRule>();
    public DbSet<AuditLogEntry> AuditLogs => Set<AuditLogEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<RiskItem>(b =>
        {
            b.ToTable("risk_register");
            b.HasKey(x => x.Id);
            b.Property(x => x.Title).HasMaxLength(200).IsRequired();
            b.Property(x => x.MitigationPlan).HasMaxLength(500).IsRequired();
            b.Property(x => x.Status).HasMaxLength(32).IsRequired();
        });
        modelBuilder.Entity<SodRule>(b =>
        {
            b.ToTable("sod_rules");
            b.HasKey(x => x.Id);
            b.Property(x => x.RoleA).HasMaxLength(100).IsRequired();
            b.Property(x => x.RoleB).HasMaxLength(100).IsRequired();
            b.Property(x => x.ConflictDescription).HasMaxLength(300).IsRequired();
        });
        modelBuilder.Entity<AuditLogEntry>(b =>
        {
            b.ToTable("audit_logs"); b.HasKey(x => x.Id);
            b.Property(x => x.Module).HasMaxLength(64).IsRequired();
            b.Property(x => x.Action).HasMaxLength(120).IsRequired();
            b.Property(x => x.ActorId).HasMaxLength(128).IsRequired();
            b.Property(x => x.EntityReference).HasMaxLength(160);
            b.Property(x => x.Details).HasMaxLength(1000);
            b.HasIndex(x => new { x.TenantId, x.OccurredAt });
        });
    }
}

public sealed class ComplianceModule : IModule
{
    public ModuleDescriptor Descriptor { get; } = new(
        Name: "Compliance",
        Schema: "compliance",
        BasePath: "/compliance",
        Icon: "lock",
        Order: 89,
        Navigation:
        [
            new("Risk & SoD governance", "/compliance/risks", CompliancePermissions.RisksRead),
            new("Immutable audit trail", "/compliance/audit", CompliancePermissions.RisksRead)
        ]);

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<ComplianceDbContext>(configuration, "compliance");
        services.AddScoped<IComplianceDbContext>(sp => sp.GetRequiredService<ComplianceDbContext>());
        services.AddValidatorsFromAssemblyContaining<CreateRiskValidator>();
        services.AddScoped<IRequestHandler<CreateRiskCommand, Result<RiskDto>>, CreateRiskHandler>();
        services.AddScoped<IRequestHandler<GetRisksQuery, Result<IReadOnlyList<RiskDto>>>, GetRisksHandler>();
        services.AddScoped<IRequestHandler<CreateSodRuleCommand, Result<SodRuleDto>>, CreateSodRuleHandler>();
        services.AddScoped<IRequestHandler<GetSodRulesQuery, Result<IReadOnlyList<SodRuleDto>>>, GetSodRulesHandler>();
        services.AddScoped<IRequestHandler<EvaluateSodConflictsQuery, Result<SodEvaluationDto>>, EvaluateSodConflictsHandler>();
        services.AddScoped<IRequestHandler<RecordAuditLogCommand, Result<AuditLogDto>>, RecordAuditLogHandler>();
        services.AddScoped<IRequestHandler<GetAuditLogsQuery, Result<IReadOnlyList<AuditLogDto>>>, GetAuditLogsHandler>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/compliance").WithTags("Compliance");
        group.MapGet("/risks", async (ISender sender, CancellationToken ct) => (await sender.Send(new GetRisksQuery(), ct)).ToHttpResult())
            .RequirePermission(CompliancePermissions.RisksRead);
        group.MapPost("/risks", async (CreateRiskCommand cmd, ISender sender, CancellationToken ct) => (await sender.Send(cmd, ct)).ToCreatedHttpResult(d => $"/api/v1/compliance/risks/{d.Id}"))
            .RequirePermission(CompliancePermissions.RisksWrite);
        group.MapGet("/sod-rules", async (ISender sender, CancellationToken ct) => (await sender.Send(new GetSodRulesQuery(), ct)).ToHttpResult())
            .RequirePermission(CompliancePermissions.SodEvaluate);
        group.MapPost("/sod-rules", async (CreateSodRuleCommand cmd, ISender sender, CancellationToken ct) => (await sender.Send(cmd, ct)).ToCreatedHttpResult(d => $"/api/v1/compliance/sod-rules/{d.Id}"))
            .RequirePermission(CompliancePermissions.RisksWrite);
        group.MapPost("/sod/evaluate", async (EvaluateSodConflictsQuery query, ISender sender, CancellationToken ct) => (await sender.Send(query, ct)).ToHttpResult())
            .RequirePermission(CompliancePermissions.SodEvaluate);
        group.MapGet("/audit-logs", async (string? module, string? search, ISender sender, CancellationToken ct) => (await sender.Send(new GetAuditLogsQuery(module, search), ct)).ToHttpResult())
            .RequirePermission(CompliancePermissions.RisksRead);
        group.MapPost("/audit-logs", async (RecordAuditLogCommand cmd, ISender sender, CancellationToken ct) => (await sender.Send(cmd, ct)).ToCreatedHttpResult(d => $"/api/v1/compliance/audit-logs/{d.Id}"))
            .RequirePermission(CompliancePermissions.RisksWrite);
    }
}
