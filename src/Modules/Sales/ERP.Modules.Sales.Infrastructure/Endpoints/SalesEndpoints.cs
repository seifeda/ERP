using ERP.BuildingBlocks.Web;
using ERP.Modules.Sales.Application.Commercial;
using ERP.Modules.Sales.Application.Customers;
using ERP.Modules.Sales.Application.Crm;
using ERP.Modules.Sales.Domain.Crm;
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

        group.MapGet("/crm/contacts", async (ISender sender, CancellationToken ct) => (await sender.Send(new GetSalesContactsQuery(), ct)).ToHttpResult())
            .WithName("GetSalesContacts").RequirePermission(SalesPermissions.CrmRead);
        group.MapPost("/crm/contacts", async (CreateSalesContactCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/sales/crm/contacts/{dto.Id}"))
            .WithName("CreateSalesContact").RequirePermission(SalesPermissions.CrmWrite);
        group.MapGet("/crm/opportunities", async (ISender sender, CancellationToken ct) => (await sender.Send(new GetSalesOpportunitiesQuery(), ct)).ToHttpResult())
            .WithName("GetSalesOpportunities").RequirePermission(SalesPermissions.CrmRead);
        group.MapPost("/crm/opportunities", async (CreateSalesOpportunityCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/sales/crm/opportunities/{dto.Id}"))
            .WithName("CreateSalesOpportunity").RequirePermission(SalesPermissions.CrmWrite);
        group.MapPost("/crm/opportunities/{id:guid}/stage", async (Guid id, MoveStageRequest request, ISender sender, CancellationToken ct) =>
            (await sender.Send(new MoveSalesOpportunityCommand(id, request.Stage, request.LossReason), ct)).ToHttpResult())
            .WithName("MoveSalesOpportunityStage").RequirePermission(SalesPermissions.CrmWrite);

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

        group.MapGet("/quotations", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetSalesQuotationsQuery(), ct)).ToHttpResult())
            .WithName("GetSalesQuotations")
            .RequirePermission(SalesPermissions.OrdersRead);

        group.MapPost("/quotations", async (CreateSalesQuotationCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/sales/quotations/{dto.Id}"))
            .WithName("CreateSalesQuotation")
            .RequirePermission(SalesPermissions.OrdersWrite);

        group.MapPost("/quotations/{id:guid}/convert", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ConvertQuotationToOrderCommand(id), ct)).ToCreatedHttpResult(dto => $"/api/v1/sales/orders/{dto.Id}"))
            .WithName("ConvertQuotationToOrder")
            .RequirePermission(SalesPermissions.OrdersWrite);

        group.MapGet("/rmas", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetRmasQuery(), ct)).ToHttpResult())
            .WithName("GetRmas")
            .RequirePermission(SalesPermissions.OrdersRead);

        group.MapPost("/rmas", async (CreateRmaCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/sales/rmas/{dto.Id}"))
            .WithName("CreateRma")
            .RequirePermission(SalesPermissions.OrdersWrite);

        group.MapPost("/rmas/{id:guid}/approve", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ApproveRmaCommand(id), ct)).ToHttpResult())
            .WithName("ApproveRma")
            .RequirePermission(SalesPermissions.OrdersConfirm);
    }

    public sealed record MoveStageRequest(OpportunityStage Stage, string? LossReason);
}
