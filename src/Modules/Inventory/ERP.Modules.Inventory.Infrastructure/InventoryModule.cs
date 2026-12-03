using ERP.BuildingBlocks;
using ERP.BuildingBlocks.Modules;
using ERP.Modules.Inventory.Application.Abstractions;
using ERP.Modules.Inventory.Application.Stock;
using ERP.Modules.Inventory.Application.Warehouses;
using ERP.Modules.Inventory.Contracts;
using ERP.Modules.Inventory.Infrastructure.Endpoints;
using ERP.Modules.Inventory.Infrastructure.Persistence;
using ERP.Modules.Inventory.Infrastructure.Services;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Modules;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.Modules.Inventory.Infrastructure;

public sealed class InventoryModule : IModule
{
    public ModuleDescriptor Descriptor { get; } = new(
        Name: "Inventory",
        Schema: "inventory",
        BasePath: "/inventory",
        Icon: "layers",
        Order: 20,
        Navigation:
        [
            new("Stock & items", "/inventory/stock", InventoryPermissions.StockRead),
            new("Warehouses", "/inventory/warehouses", InventoryPermissions.WarehousesRead),
            new("Stock movements", "/inventory/movements", InventoryPermissions.StockRead)
        ]);

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<InventoryDbContext>(configuration, "inventory");
        services.AddScoped<IInventoryDbContext>(sp => sp.GetRequiredService<InventoryDbContext>());

        services.AddValidatorsFromAssemblyContaining<CreateWarehouseValidator>();

        services.AddScoped<IRequestHandler<CreateWarehouseCommand, Result<WarehouseDto>>, CreateWarehouseHandler>();
        services.AddScoped<IRequestHandler<GetWarehousesQuery, Result<IReadOnlyList<WarehouseDto>>>, GetWarehousesHandler>();

        services.AddScoped<IRequestHandler<CreateStockItemCommand, Result<StockItemDto>>, CreateStockItemHandler>();
        services.AddScoped<IRequestHandler<AdjustStockCommand, Result>, AdjustStockHandler>();
        services.AddScoped<IRequestHandler<GetStockOverviewQuery, Result<IReadOnlyList<StockItemDto>>>, GetStockOverviewHandler>();
        services.AddScoped<IRequestHandler<GetStockMovementsQuery, Result<IReadOnlyList<StockMovementDto>>>, GetStockMovementsHandler>();

        services.AddScoped<IInventoryStockContract, InventoryStockContractService>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) =>
        endpoints.MapInventoryEndpoints();
}
