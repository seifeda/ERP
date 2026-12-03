using ERP.BuildingBlocks.Web;
using ERP.Modules.Sales.Application.Customers;
using ERP.Modules.Sales.Application.Orders;
using ERP.Modules.Sales.Contracts;
using ERP.SharedKernel.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ERP.Modules.Sales.Infrastructure.Endpoints;

public static class SalesEndpoints
{
    public static void MapSalesEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/sales").WithTags("Sales");

        group.MapGet("/customers", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetCustomersQuery(), ct)).ToHttpResult())
            .WithName("GetCustomers")
            .RequirePermission(SalesPermissions.CustomersRead);

        group.MapPost("/customers", async (CreateCustomerCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/sales/customers/{dto.Id}"))
            .WithName("CreateCustomer")
            .RequirePermission(SalesPermissions.CustomersWrite);

        group.MapGet("/orders", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetSalesOrdersQuery(), ct)).ToHttpResult())
            .WithName("GetSalesOrders")
            .RequirePermission(SalesPermissions.OrdersRead);

        group.MapPost("/orders", async (CreateSalesOrderCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/sales/orders/{dto.Id}"))
            .WithName("CreateSalesOrder")
            .RequirePermission(SalesPermissions.OrdersWrite);

        group.MapPost("/orders/{id:guid}/confirm", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ConfirmSalesOrderCommand(id), ct)).ToHttpResult())
            .WithName("ConfirmSalesOrder")
            .RequirePermission(SalesPermissions.OrdersConfirm);

        group.MapPost("/orders/{id:guid}/ship", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ShipSalesOrderCommand(id), ct)).ToHttpResult())
            .WithName("ShipSalesOrder")
            .RequirePermission(SalesPermissions.OrdersConfirm);
    }
}
