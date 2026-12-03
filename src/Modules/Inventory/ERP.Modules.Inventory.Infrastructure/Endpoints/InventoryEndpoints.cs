using ERP.BuildingBlocks.Web;
using ERP.Modules.Inventory.Application.Stock;
using ERP.Modules.Inventory.Application.Warehouses;
using ERP.Modules.Inventory.Contracts;
using ERP.SharedKernel.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ERP.Modules.Inventory.Infrastructure.Endpoints;

public static class InventoryEndpoints
{
    public static void MapInventoryEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/inventory")
            .WithTags("Inventory");

        group.MapGet("/warehouses", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetWarehousesQuery(), ct)).ToHttpResult())
            .WithName("GetWarehouses")
            .WithSummary("List warehouses")
            .RequirePermission(InventoryPermissions.WarehousesRead);

        group.MapPost("/warehouses", async (CreateWarehouseCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/inventory/warehouses/{dto.Id}"))
            .WithName("CreateWarehouse")
            .WithSummary("Create a warehouse")
            .RequirePermission(InventoryPermissions.WarehousesWrite);

        group.MapGet("/stock", async (string? search, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetStockOverviewQuery(search), ct)).ToHttpResult())
            .WithName("GetStockOverview")
            .WithSummary("List stock items and balances")
            .RequirePermission(InventoryPermissions.StockRead);

        group.MapPost("/items", async (CreateStockItemCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/inventory/items/{dto.Id}"))
            .WithName("CreateStockItem")
            .WithSummary("Create a stock item SKU")
            .RequirePermission(InventoryPermissions.StockWrite);

        group.MapPost("/adjustments", async (AdjustStockCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToHttpResult())
            .WithName("AdjustStock")
            .WithSummary("Receive or adjust stock balance")
            .RequirePermission(InventoryPermissions.StockWrite);

        group.MapGet("/movements", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetStockMovementsQuery(), ct)).ToHttpResult())
            .WithName("GetStockMovements")
            .WithSummary("List stock movements")
            .RequirePermission(InventoryPermissions.StockRead);
    }
}
