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
            new("Stock movements", "/inventory/movements", InventoryPermissions.StockRead),
            new("Lot traceability", "/inventory/lots", InventoryPermissions.StockRead),
            new("Cycle counts", "/inventory/cycle-counts", InventoryPermissions.StockRead),
            new("Replenishment", "/inventory/replenishment", InventoryPermissions.StockRead),
            new("Serial tracking", "/inventory/serials", InventoryPermissions.StockRead),
            new("RFID lookup", "/inventory/rfid", InventoryPermissions.StockRead),
            new("Directed picking", "/inventory/picking", InventoryPermissions.StockRead),
            new("Transfers & valuation", "/inventory/transfers", InventoryPermissions.StockRead)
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
        services.AddScoped<IRequestHandler<GetStockReplenishmentQuery, Result<IReadOnlyList<StockReplenishmentDto>>>, GetStockReplenishmentHandler>();
        services.AddScoped<IRequestHandler<GetStockMovementsQuery, Result<IReadOnlyList<StockMovementDto>>>, GetStockMovementsHandler>();
        services.AddScoped<IRequestHandler<GetStockLotTraceabilityQuery, Result<IReadOnlyList<StockLotBalanceDto>>>, GetStockLotTraceabilityHandler>();
        services.AddScoped<IRequestHandler<GetStockSerialsQuery, Result<IReadOnlyList<StockSerialDto>>>, GetStockSerialsHandler>();
        services.AddScoped<IRequestHandler<AssignStockSerialRfidEpcCommand, Result>, AssignStockSerialRfidEpcHandler>();
        services.AddScoped<IRequestHandler<CreateCycleCountCommand, Result<CycleCountSummaryDto>>, CreateCycleCountHandler>();
        services.AddScoped<IRequestHandler<GetCycleCountsQuery, Result<IReadOnlyList<CycleCountSummaryDto>>>, GetCycleCountsHandler>();
        services.AddScoped<IRequestHandler<GetCycleCountDetailsQuery, Result<CycleCountDetailsDto>>, GetCycleCountDetailsHandler>();
        services.AddScoped<IRequestHandler<RecordCycleCountLineCommand, Result>, RecordCycleCountLineHandler>();
        services.AddScoped<IRequestHandler<RefreshCycleCountCommand, Result>, RefreshCycleCountHandler>();
        services.AddScoped<IRequestHandler<PostCycleCountCommand, Result>, PostCycleCountHandler>();
        services.AddScoped<IRequestHandler<CreatePickWaveCommand, Result<PickWaveDetailsDto>>, CreatePickWaveHandler>();
        services.AddScoped<IRequestHandler<CreateReservationPickWaveCommand, Result>, CreateReservationPickWaveHandler>();
        services.AddScoped<IRequestHandler<GetPickWavesQuery, Result<IReadOnlyList<PickWaveSummaryDto>>>, GetPickWavesHandler>();
        services.AddScoped<IRequestHandler<GetPickWaveDetailsQuery, Result<PickWaveDetailsDto>>, GetPickWaveDetailsHandler>();
        services.AddScoped<IRequestHandler<RecordPickLineCommand, Result>, RecordPickLineHandler>();
        services.AddScoped<IRequestHandler<PostPickWaveCommand, Result>, PostPickWaveHandler>();
        services.AddScoped<IRequestHandler<CreateStockTransferCommand, Result<StockTransferDto>>, CreateStockTransferHandler>();
        services.AddScoped<IRequestHandler<ReceiveStockTransferCommand, Result>, ReceiveStockTransferHandler>();
        services.AddScoped<IRequestHandler<GetStockTransfersQuery, Result<IReadOnlyList<StockTransferDto>>>, GetStockTransfersHandler>();
        services.AddScoped<IRequestHandler<RecordItemCostCommand, Result<InventoryValuationDto>>, RecordItemCostHandler>();
        services.AddScoped<IRequestHandler<GetInventoryValuationQuery, Result<IReadOnlyList<InventoryValuationDto>>>, GetInventoryValuationHandler>();

        services.AddScoped<IInventoryStockContract, InventoryStockContractService>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) =>
        endpoints.MapInventoryEndpoints();
}
