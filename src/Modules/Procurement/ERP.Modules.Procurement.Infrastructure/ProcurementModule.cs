using ERP.BuildingBlocks;
using ERP.BuildingBlocks.Modules;
using ERP.Modules.Procurement.Application.Abstractions;
using ERP.Modules.Procurement.Application.Orders;
using ERP.Modules.Procurement.Application.Vendors;
using ERP.Modules.Procurement.Contracts;
using ERP.Modules.Procurement.Infrastructure.Endpoints;
using ERP.Modules.Procurement.Infrastructure.Persistence;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Modules;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.Modules.Procurement.Infrastructure;

public sealed class ProcurementModule : IModule
{
    public ModuleDescriptor Descriptor { get; } = new(
        Name: "Procurement",
        Schema: "procurement",
        BasePath: "/procurement",
        Icon: "layers",
        Order: 30,
        Navigation:
        [
            new("Purchase orders", "/procurement/orders", ProcurementPermissions.OrdersRead),
            new("Vendors", "/procurement/vendors", ProcurementPermissions.VendorsRead),
            new("Goods receipts", "/procurement/receipts", ProcurementPermissions.OrdersRead),
            new("Supplier invoices", "/procurement/invoices", ProcurementPermissions.InvoicesRead)
        ]);

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<ProcurementDbContext>(configuration, "procurement");
        services.AddScoped<IProcurementDbContext>(sp => sp.GetRequiredService<ProcurementDbContext>());

        services.AddValidatorsFromAssemblyContaining<CreateVendorValidator>();

        services.AddScoped<IRequestHandler<CreateVendorCommand, Result<VendorDto>>, CreateVendorHandler>();
        services.AddScoped<IRequestHandler<GetVendorsQuery, Result<IReadOnlyList<VendorDto>>>, GetVendorsHandler>();

        services.AddScoped<IRequestHandler<CreatePurchaseOrderCommand, Result<PurchaseOrderDto>>, CreatePurchaseOrderHandler>();
        services.AddScoped<IRequestHandler<ApprovePurchaseOrderCommand, Result>, ApprovePurchaseOrderHandler>();
        services.AddScoped<IRequestHandler<ReceiveGoodsCommand, Result<GoodsReceiptDto>>, ReceiveGoodsHandler>();
        services.AddScoped<IRequestHandler<GetPurchaseOrdersQuery, Result<IReadOnlyList<PurchaseOrderDto>>>, GetPurchaseOrdersHandler>();
        services.AddScoped<IRequestHandler<GetGoodsReceiptsQuery, Result<IReadOnlyList<GoodsReceiptDto>>>, GetGoodsReceiptsHandler>();
        services.AddScoped<IRequestHandler<RecordSupplierInvoiceCommand, Result<SupplierInvoiceDto>>, RecordSupplierInvoiceHandler>();
        services.AddScoped<IRequestHandler<GetSupplierInvoicesQuery, Result<IReadOnlyList<SupplierInvoiceDto>>>, GetSupplierInvoicesHandler>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) =>
        endpoints.MapProcurementEndpoints();
}
