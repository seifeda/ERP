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

        group.MapGet("/replenishment", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetStockReplenishmentQuery(), ct)).ToHttpResult())
            .WithName("GetStockReplenishment")
            .WithSummary("List stock items below reorder point with suggested quantities")
            .RequirePermission(InventoryPermissions.StockRead);

        group.MapGet("/picking", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetPickWavesQuery(), ct)).ToHttpResult())
            .WithName("GetPickWaves")
            .RequirePermission(InventoryPermissions.StockRead);

        group.MapPost("/picking", async (CreatePickWaveCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(x => $"/api/v1/inventory/picking/{x.Summary.Id}"))
            .WithName("CreatePickWave")
            .RequirePermission(InventoryPermissions.StockWrite);

        group.MapGet("/picking/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetPickWaveDetailsQuery(id), ct)).ToHttpResult())
            .WithName("GetPickWaveDetails")
            .RequirePermission(InventoryPermissions.StockRead);

        group.MapPut("/picking/lines/{lineId:guid}", async (Guid lineId, RecordPickLineRequest body, ISender sender, CancellationToken ct) =>
            (await sender.Send(new RecordPickLineCommand(lineId, body.PickedQuantity, body.SerialNumbers), ct)).ToHttpResult())
            .WithName("RecordPickLine")
            .RequirePermission(InventoryPermissions.StockWrite);

        group.MapPost("/picking/{id:guid}/post", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new PostPickWaveCommand(id), ct)).ToHttpResult())
            .WithName("PostPickWave")
            .RequirePermission(InventoryPermissions.StockWrite);

        group.MapGet("/transfers", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetStockTransfersQuery(), ct)).ToHttpResult())
            .WithName("GetStockTransfers")
            .RequirePermission(InventoryPermissions.StockRead);

        group.MapPost("/transfers", async (CreateStockTransferCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/inventory/transfers/{dto.Id}"))
            .WithName("CreateStockTransfer")
            .RequirePermission(InventoryPermissions.StockWrite);

        group.MapPost("/transfers/{id:guid}/receive", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ReceiveStockTransferCommand(id), ct)).ToHttpResult())
            .WithName("ReceiveStockTransfer")
            .RequirePermission(InventoryPermissions.StockWrite);

        group.MapGet("/valuation", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetInventoryValuationQuery(), ct)).ToHttpResult())
            .WithName("GetInventoryValuation")
            .RequirePermission(InventoryPermissions.StockRead);

        group.MapPost("/valuation/cost", async (RecordItemCostCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToHttpResult())
            .WithName("RecordItemCost")
            .RequirePermission(InventoryPermissions.StockWrite);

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

        group.MapGet("/lots", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetStockLotTraceabilityQuery(), ct)).ToHttpResult())
            .WithName("GetStockLotTraceability")
            .WithSummary("List lot balances with expiration status")
            .RequirePermission(InventoryPermissions.StockRead);

        group.MapGet("/serials", async (string? search, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetStockSerialsQuery(search), ct)).ToHttpResult())
            .WithName("GetStockSerials")
            .WithSummary("List serial tracked stock and movement references")
            .RequirePermission(InventoryPermissions.StockRead);

        group.MapPut("/rfid/tags", async (AssignStockSerialRfidEpcCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToHttpResult())
            .WithName("AssignStockSerialRfidEpc")
            .WithSummary("Assign an RFID EPC to a serialized stock unit")
            .RequirePermission(InventoryPermissions.StockWrite);

        group.MapGet("/rfid/lookup", async (string epc, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetStockSerialsQuery(epc), ct)).ToHttpResult())
            .WithName("LookupRfidEpc")
            .WithSummary("Look up an RFID EPC in the serialized inventory registry")
            .RequirePermission(InventoryPermissions.StockRead);

        group.MapGet("/cycle-counts", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetCycleCountsQuery(), ct)).ToHttpResult())
            .WithName("GetCycleCounts")
            .RequirePermission(InventoryPermissions.StockRead);

        group.MapPost("/cycle-counts", async (CreateCycleCountCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(x => $"/api/v1/inventory/cycle-counts/{x.Id}"))
            .WithName("CreateCycleCount")
            .RequirePermission(InventoryPermissions.StockWrite);

        group.MapGet("/cycle-counts/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetCycleCountDetailsQuery(id), ct)).ToHttpResult())
            .WithName("GetCycleCountDetails")
            .RequirePermission(InventoryPermissions.StockRead);

        group.MapPut("/cycle-counts/lines/{lineId:guid}", async (Guid lineId, RecordCycleCountRequest body, ISender sender, CancellationToken ct) =>
            (await sender.Send(new RecordCycleCountLineCommand(lineId, body.CountedQuantity, body.CountedSerialNumbers), ct)).ToHttpResult())
            .WithName("RecordCycleCountLine")
            .RequirePermission(InventoryPermissions.StockWrite);

        group.MapPost("/cycle-counts/{id:guid}/refresh", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new RefreshCycleCountCommand(id), ct)).ToHttpResult())
            .WithName("RefreshCycleCount")
            .RequirePermission(InventoryPermissions.StockWrite);

        group.MapPost("/cycle-counts/{id:guid}/post", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new PostCycleCountCommand(id), ct)).ToHttpResult())
            .WithName("PostCycleCount")
            .RequirePermission(InventoryPermissions.StockWrite);
    }
}

public sealed record RecordCycleCountRequest(decimal? CountedQuantity = null, string[]? CountedSerialNumbers = null);
public sealed record RecordPickLineRequest(decimal? PickedQuantity = null, string[]? SerialNumbers = null);
