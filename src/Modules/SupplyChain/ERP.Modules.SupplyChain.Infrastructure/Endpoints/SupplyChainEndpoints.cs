using ERP.BuildingBlocks.Web;
using ERP.Modules.SupplyChain.Application.Logistics;
using ERP.Modules.SupplyChain.Contracts;
using ERP.SharedKernel.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ERP.Modules.SupplyChain.Infrastructure.Endpoints;

public static class SupplyChainEndpoints
{
    public static void MapSupplyChainEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/supplychain").WithTags("SupplyChain");

        group.MapGet("/carriers", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetCarriersQuery(), ct)).ToHttpResult())
            .RequirePermission(SupplyChainPermissions.ShipmentsRead);

        group.MapPost("/carriers", async (CreateCarrierCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/supplychain/carriers/{dto.Id}"))
            .RequirePermission(SupplyChainPermissions.ShipmentsWrite);

        group.MapGet("/shipments", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetShipmentsQuery(), ct)).ToHttpResult())
            .RequirePermission(SupplyChainPermissions.ShipmentsRead);

        group.MapPost("/shipments", async (CreateShipmentCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/supplychain/shipments/{dto.Id}"))
            .RequirePermission(SupplyChainPermissions.ShipmentsWrite);

        group.MapPost("/shipments/{id:guid}/dispatch", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new DispatchShipmentCommand(id), ct)).ToHttpResult())
            .RequirePermission(SupplyChainPermissions.ShipmentsWrite);

        group.MapPost("/shipments/{id:guid}/deliver", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new DeliverShipmentCommand(id), ct)).ToHttpResult())
            .RequirePermission(SupplyChainPermissions.ShipmentsWrite);

        group.MapGet("/shipments/{id:guid}/landed-cost", async (Guid id, decimal units, ISender sender, CancellationToken ct) =>
            (await sender.Send(new CalculateLandedCostAllocationQuery(id, units), ct)).ToHttpResult())
            .RequirePermission(SupplyChainPermissions.ShipmentsRead);

        group.MapGet("/scorecards", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetSupplierScorecardsQuery(), ct)).ToHttpResult())
            .RequirePermission(SupplyChainPermissions.ShipmentsRead);

        group.MapPost("/scorecards", async (RecordSupplierScorecardCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/supplychain/scorecards/{dto.Id}"))
            .RequirePermission(SupplyChainPermissions.ShipmentsWrite);
    }
}
