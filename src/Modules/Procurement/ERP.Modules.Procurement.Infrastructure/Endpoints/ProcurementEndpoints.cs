using ERP.BuildingBlocks.Web;
using ERP.Modules.Procurement.Application.Orders;
using ERP.Modules.Procurement.Application.Requisitions;
using ERP.Modules.Procurement.Application.Vendors;
using ERP.Modules.Procurement.Contracts;
using ERP.SharedKernel.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ERP.Modules.Procurement.Infrastructure.Endpoints;

public static class ProcurementEndpoints
{
    public static void MapProcurementEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/procurement").WithTags("Procurement");

        group.MapGet("/vendors", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetVendorsQuery(), ct)).ToHttpResult())
            .WithName("GetVendors")
            .RequirePermission(ProcurementPermissions.VendorsRead);

        group.MapPost("/vendors", async (CreateVendorCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/procurement/vendors/{dto.Id}"))
            .WithName("CreateVendor")
            .RequirePermission(ProcurementPermissions.VendorsWrite);

        group.MapGet("/orders", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetPurchaseOrdersQuery(), ct)).ToHttpResult())
            .WithName("GetPurchaseOrders")
            .RequirePermission(ProcurementPermissions.OrdersRead);

        group.MapPost("/orders", async (CreatePurchaseOrderCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/procurement/orders/{dto.Id}"))
            .WithName("CreatePurchaseOrder")
            .RequirePermission(ProcurementPermissions.OrdersWrite);

        group.MapPost("/orders/{id:guid}/approve", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ApprovePurchaseOrderCommand(id), ct)).ToHttpResult())
            .WithName("ApprovePurchaseOrder")
            .RequirePermission(ProcurementPermissions.OrdersApprove);

        group.MapGet("/receipts", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetGoodsReceiptsQuery(), ct)).ToHttpResult())
            .WithName("GetGoodsReceipts")
            .RequirePermission(ProcurementPermissions.OrdersRead);

        group.MapPost("/receipts", async (ReceiveGoodsCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/procurement/receipts/{dto.Id}"))
            .WithName("ReceiveGoods")
            .RequirePermission(ProcurementPermissions.ReceiptsWrite);

        group.MapGet("/invoices", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetSupplierInvoicesQuery(), ct)).ToHttpResult())
            .WithName("GetSupplierInvoices")
            .RequirePermission(ProcurementPermissions.InvoicesRead);

        group.MapPost("/invoices", async (RecordSupplierInvoiceCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/procurement/invoices/{dto.Id}"))
            .WithName("RecordSupplierInvoice")
            .RequirePermission(ProcurementPermissions.InvoicesWrite);

        group.MapGet("/requisitions", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetPurchaseRequisitionsQuery(), ct)).ToHttpResult())
            .WithName("GetPurchaseRequisitions")
            .RequirePermission(ProcurementPermissions.OrdersRead);

        group.MapPost("/requisitions", async (CreatePurchaseRequisitionCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/procurement/requisitions/{dto.Id}"))
            .WithName("CreatePurchaseRequisition")
            .RequirePermission(ProcurementPermissions.OrdersWrite);

        group.MapPost("/requisitions/{id:guid}/approve", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ApprovePurchaseRequisitionCommand(id), ct)).ToHttpResult())
            .WithName("ApprovePurchaseRequisition")
            .RequirePermission(ProcurementPermissions.OrdersApprove);

        group.MapPost("/requisitions/{id:guid}/convert", async (Guid id, ConvertRequisitionRequest body, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ConvertRequisitionToPoCommand(id, body.VendorId, body.Currency ?? "USD"), ct)).ToCreatedHttpResult(dto => $"/api/v1/procurement/orders/{dto.Id}"))
            .WithName("ConvertRequisitionToPo")
            .RequirePermission(ProcurementPermissions.OrdersWrite);
    }
}

public sealed record ConvertRequisitionRequest(Guid VendorId, string? Currency = "USD");
