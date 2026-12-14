using ERP.BuildingBlocks.Web;
using ERP.Modules.Manufacturing.Application.Production;
using ERP.Modules.Manufacturing.Contracts;
using ERP.SharedKernel.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ERP.Modules.Manufacturing.Infrastructure.Endpoints;

public static class ManufacturingEndpoints
{
    public static void MapManufacturingEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/manufacturing").WithTags("Manufacturing");

        group.MapGet("/work-centers", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetWorkCentersQuery(), ct)).ToHttpResult())
            .RequirePermission(ManufacturingPermissions.BomsRead);

        group.MapPost("/work-centers", async (CreateWorkCenterCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/manufacturing/work-centers/{dto.Id}"))
            .RequirePermission(ManufacturingPermissions.BomsWrite);

        group.MapGet("/boms", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetBomsQuery(), ct)).ToHttpResult())
            .RequirePermission(ManufacturingPermissions.BomsRead);

        group.MapPost("/boms", async (CreateBomCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/manufacturing/boms/{dto.Id}"))
            .RequirePermission(ManufacturingPermissions.BomsWrite);

        group.MapGet("/orders", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetProductionOrdersQuery(), ct)).ToHttpResult())
            .RequirePermission(ManufacturingPermissions.OrdersRead);

        group.MapPost("/orders", async (CreateProductionOrderCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/manufacturing/orders/{dto.Id}"))
            .RequirePermission(ManufacturingPermissions.OrdersWrite);

        group.MapPost("/orders/{id:guid}/release", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ReleaseProductionOrderCommand(id), ct)).ToHttpResult())
            .RequirePermission(ManufacturingPermissions.OrdersWrite);

        group.MapPost("/orders/{id:guid}/complete", async (Guid id, CompleteOrderRequest body, ISender sender, CancellationToken ct) =>
            (await sender.Send(new CompleteProductionOrderCommand(id, body.CompletedQty, body.ScrapQty, body.SerialNumbers, body.BackflushComponents), ct)).ToHttpResult())
            .RequirePermission(ManufacturingPermissions.OrdersWrite);

        group.MapGet("/mrp", async (Guid bomId, decimal demandQty, Guid? warehouseId, ISender sender, CancellationToken ct) =>
            (await sender.Send(new RunMrpQuery(bomId, demandQty, warehouseId), ct)).ToHttpResult())
            .RequirePermission(ManufacturingPermissions.OrdersRead);

        group.MapGet("/shop-floor", async (Guid? productionOrderId, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetShopFloorLogsQuery(productionOrderId), ct)).ToHttpResult())
            .RequirePermission(ManufacturingPermissions.OrdersRead);

        group.MapPost("/shop-floor", async (LogShopFloorTimeCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/manufacturing/shop-floor/{dto.Id}"))
            .RequirePermission(ManufacturingPermissions.OrdersWrite);
    }
}

public sealed record CompleteOrderRequest(decimal CompletedQty, decimal ScrapQty = 0m, string[]? SerialNumbers = null, bool BackflushComponents = true);
