using ERP.BuildingBlocks;
using ERP.BuildingBlocks.Modules;
using ERP.Modules.SupplyChain.Application.Abstractions;
using ERP.Modules.SupplyChain.Application.Logistics;
using ERP.Modules.SupplyChain.Contracts;
using ERP.Modules.SupplyChain.Infrastructure.Endpoints;
using ERP.Modules.SupplyChain.Infrastructure.Persistence;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Modules;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.Modules.SupplyChain.Infrastructure;

public sealed class SupplyChainModule : IModule
{
    public ModuleDescriptor Descriptor { get; } = new(
        Name: "Supply Chain",
        Schema: "supplychain",
        BasePath: "/supplychain",
        Icon: "layers",
        Order: 70,
        Navigation:
        [
            new("Shipments & landed cost", "/supplychain/shipments", SupplyChainPermissions.ShipmentsRead),
            new("Carriers", "/supplychain/carriers", SupplyChainPermissions.ShipmentsRead),
            new("Supplier scorecards", "/supplychain/scorecards", SupplyChainPermissions.ShipmentsRead)
        ]);

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<SupplyChainDbContext>(configuration, "supplychain");
        services.AddScoped<ISupplyChainDbContext>(sp => sp.GetRequiredService<SupplyChainDbContext>());

        services.AddValidatorsFromAssemblyContaining<CreateCarrierValidator>();

        services.AddScoped<IRequestHandler<CreateCarrierCommand, Result<CarrierDto>>, CreateCarrierHandler>();
        services.AddScoped<IRequestHandler<GetCarriersQuery, Result<IReadOnlyList<CarrierDto>>>, GetCarriersHandler>();
        services.AddScoped<IRequestHandler<CreateShipmentCommand, Result<ShipmentDto>>, CreateShipmentHandler>();
        services.AddScoped<IRequestHandler<DispatchShipmentCommand, Result>, DispatchShipmentHandler>();
        services.AddScoped<IRequestHandler<DeliverShipmentCommand, Result>, DeliverShipmentHandler>();
        services.AddScoped<IRequestHandler<GetShipmentsQuery, Result<IReadOnlyList<ShipmentDto>>>, GetShipmentsHandler>();
        services.AddScoped<IRequestHandler<RecordSupplierScorecardCommand, Result<SupplierScorecardDto>>, RecordSupplierScorecardHandler>();
        services.AddScoped<IRequestHandler<GetSupplierScorecardsQuery, Result<IReadOnlyList<SupplierScorecardDto>>>, GetSupplierScorecardsHandler>();
        services.AddScoped<IRequestHandler<CalculateLandedCostAllocationQuery, Result<LandedCostAllocationDto>>, CalculateLandedCostAllocationHandler>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) =>
        endpoints.MapSupplyChainEndpoints();
}
