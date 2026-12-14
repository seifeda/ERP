using ERP.BuildingBlocks;
using ERP.BuildingBlocks.Modules;
using ERP.Modules.Manufacturing.Application.Abstractions;
using ERP.Modules.Manufacturing.Application.Production;
using ERP.Modules.Manufacturing.Contracts;
using ERP.Modules.Manufacturing.Infrastructure.Endpoints;
using ERP.Modules.Manufacturing.Infrastructure.Persistence;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Modules;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.Modules.Manufacturing.Infrastructure;

public sealed class ManufacturingModule : IModule
{
    public ModuleDescriptor Descriptor { get; } = new(
        Name: "Manufacturing",
        Schema: "manufacturing",
        BasePath: "/manufacturing",
        Icon: "layers",
        Order: 50,
        Navigation:
        [
            new("Production orders", "/manufacturing/orders", ManufacturingPermissions.OrdersRead),
            new("Bills of materials", "/manufacturing/boms", ManufacturingPermissions.BomsRead),
            new("Work centers", "/manufacturing/work-centers", ManufacturingPermissions.BomsRead),
            new("MRP & shop floor", "/manufacturing/mrp", ManufacturingPermissions.OrdersRead)
        ]);

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<ManufacturingDbContext>(configuration, "manufacturing");
        services.AddScoped<IManufacturingDbContext>(sp => sp.GetRequiredService<ManufacturingDbContext>());

        services.AddValidatorsFromAssemblyContaining<CreateWorkCenterValidator>();

        services.AddScoped<IRequestHandler<CreateWorkCenterCommand, Result<WorkCenterDto>>, CreateWorkCenterHandler>();
        services.AddScoped<IRequestHandler<GetWorkCentersQuery, Result<IReadOnlyList<WorkCenterDto>>>, GetWorkCentersHandler>();
        services.AddScoped<IRequestHandler<CreateBomCommand, Result<BomDto>>, CreateBomHandler>();
        services.AddScoped<IRequestHandler<GetBomsQuery, Result<IReadOnlyList<BomDto>>>, GetBomsHandler>();
        services.AddScoped<IRequestHandler<CreateProductionOrderCommand, Result<ProductionOrderDto>>, CreateProductionOrderHandler>();
        services.AddScoped<IRequestHandler<ReleaseProductionOrderCommand, Result>, ReleaseProductionOrderHandler>();
        services.AddScoped<IRequestHandler<CompleteProductionOrderCommand, Result>, CompleteProductionOrderHandler>();
        services.AddScoped<IRequestHandler<GetProductionOrdersQuery, Result<IReadOnlyList<ProductionOrderDto>>>, GetProductionOrdersHandler>();
        services.AddScoped<IRequestHandler<RunMrpQuery, Result<MrpPlanDto>>, RunMrpHandler>();
        services.AddScoped<IRequestHandler<LogShopFloorTimeCommand, Result<ShopFloorLogDto>>, LogShopFloorTimeHandler>();
        services.AddScoped<IRequestHandler<GetShopFloorLogsQuery, Result<IReadOnlyList<ShopFloorLogDto>>>, GetShopFloorLogsHandler>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) =>
        endpoints.MapManufacturingEndpoints();
}
