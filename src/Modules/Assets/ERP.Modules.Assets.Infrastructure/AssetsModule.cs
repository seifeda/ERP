using ERP.BuildingBlocks;
using ERP.BuildingBlocks.Modules;
using ERP.BuildingBlocks.Persistence;
using ERP.BuildingBlocks.Web;
using ERP.Modules.Assets.Application.FixedAssets;
using ERP.Modules.Assets.Contracts;
using ERP.Modules.Assets.Domain.FixedAssets;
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

namespace ERP.Modules.Assets.Infrastructure;

public sealed class AssetsDbContext(
    DbContextOptions<AssetsDbContext> options,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ModuleDbContext(options, tenantContext, currentUser, clock), IAssetsDbContext
{
    protected override string Schema => "assets";
    public DbSet<FixedAsset> FixedAssets => Set<FixedAsset>();
    public DbSet<MaintenanceWorkOrder> MaintenanceWorkOrders => Set<MaintenanceWorkOrder>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<FixedAsset>(b =>
        {
            b.ToTable("fixed_assets");
            b.HasKey(x => x.Id);
            b.Property(x => x.AssetTag).HasMaxLength(32).IsRequired();
            b.Property(x => x.Name).HasMaxLength(200).IsRequired();
            b.Property(x => x.Category).HasMaxLength(80).IsRequired();
            b.Property(x => x.AcquisitionCost).HasPrecision(19, 4);
            b.Property(x => x.SalvageValue).HasPrecision(19, 4);
            b.Property(x => x.AccumulatedDepreciation).HasPrecision(19, 4);
            b.HasIndex(x => new { x.TenantId, x.AssetTag }).IsUnique();
        });
        modelBuilder.Entity<MaintenanceWorkOrder>(b =>
        {
            b.ToTable("maintenance_work_orders"); b.HasKey(x => x.Id);
            b.Property(x => x.WorkOrderNumber).HasMaxLength(40).IsRequired();
            b.Property(x => x.Description).HasMaxLength(400).IsRequired();
            b.Property(x => x.EstimatedCost).HasPrecision(19, 4);
        });
    }
}

public sealed class AssetsModule : IModule
{
    public ModuleDescriptor Descriptor { get; } = new(
        Name: "Assets",
        Schema: "assets",
        BasePath: "/assets",
        Icon: "layers",
        Order: 88,
        Navigation:
        [
            new("Fixed asset register", "/assets", AssetsPermissions.AssetsRead),
            new("Maintenance & disposal", "/assets/maintenance", AssetsPermissions.AssetsRead)
        ]);

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<AssetsDbContext>(configuration, "assets");
        services.AddScoped<IAssetsDbContext>(sp => sp.GetRequiredService<AssetsDbContext>());
        services.AddValidatorsFromAssemblyContaining<AcquireAssetValidator>();
        services.AddScoped<IRequestHandler<AcquireAssetCommand, Result<AssetDto>>, AcquireAssetHandler>();
        services.AddScoped<IRequestHandler<RunDepreciationCommand, Result<decimal>>, RunDepreciationHandler>();
        services.AddScoped<IRequestHandler<GetAssetsQuery, Result<IReadOnlyList<AssetDto>>>, GetAssetsHandler>();
        services.AddScoped<IRequestHandler<ScheduleMaintenanceCommand, Result<MaintenanceWorkOrderDto>>, ScheduleMaintenanceHandler>();
        services.AddScoped<IRequestHandler<CompleteMaintenanceCommand, Result>, CompleteMaintenanceHandler>();
        services.AddScoped<IRequestHandler<GetMaintenanceWorkOrdersQuery, Result<IReadOnlyList<MaintenanceWorkOrderDto>>>, GetMaintenanceWorkOrdersHandler>();
        services.AddScoped<IRequestHandler<DisposeAssetCommand, Result<AssetDisposalResultDto>>, DisposeAssetHandler>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/assets").WithTags("Assets");
        group.MapGet("/", async (ISender sender, CancellationToken ct) => (await sender.Send(new GetAssetsQuery(), ct)).ToHttpResult())
            .RequirePermission(AssetsPermissions.AssetsRead);
        group.MapPost("/", async (AcquireAssetCommand cmd, ISender sender, CancellationToken ct) => (await sender.Send(cmd, ct)).ToCreatedHttpResult(d => $"/api/v1/assets/{d.Id}"))
            .RequirePermission(AssetsPermissions.AssetsWrite);
        group.MapPost("/depreciation/run", async (ISender sender, CancellationToken ct) => (await sender.Send(new RunDepreciationCommand(), ct)).ToHttpResult())
            .RequirePermission(AssetsPermissions.DepreciationRun);

        group.MapGet("/maintenance", async (ISender sender, CancellationToken ct) => (await sender.Send(new GetMaintenanceWorkOrdersQuery(), ct)).ToHttpResult())
            .RequirePermission(AssetsPermissions.AssetsRead);
        group.MapPost("/maintenance", async (ScheduleMaintenanceCommand cmd, ISender sender, CancellationToken ct) => (await sender.Send(cmd, ct)).ToCreatedHttpResult(d => $"/api/v1/assets/maintenance/{d.Id}"))
            .RequirePermission(AssetsPermissions.AssetsWrite);
        group.MapPost("/maintenance/{id:guid}/complete", async (Guid id, ISender sender, CancellationToken ct) => (await sender.Send(new CompleteMaintenanceCommand(id), ct)).ToHttpResult())
            .RequirePermission(AssetsPermissions.AssetsWrite);
        group.MapPost("/{id:guid}/dispose", async (Guid id, DisposeAssetRequest body, ISender sender, CancellationToken ct) =>
            (await sender.Send(new DisposeAssetCommand(id, body.Proceeds), ct)).ToHttpResult())
            .RequirePermission(AssetsPermissions.AssetsWrite);
    }
}

public sealed record DisposeAssetRequest(decimal Proceeds);
