using ERP.BuildingBlocks;
using ERP.BuildingBlocks.Modules;
using ERP.Modules.Sales.Application.Abstractions;
using ERP.Modules.Sales.Application.Commercial;
using ERP.Modules.Sales.Application.Customers;
using ERP.Modules.Sales.Application.Crm;
using ERP.Modules.Sales.Application.Orders;
using ERP.Modules.Sales.Contracts;
using ERP.Modules.Sales.Infrastructure.Endpoints;
using ERP.Modules.Sales.Infrastructure.Persistence;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Modules;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.Modules.Sales.Infrastructure;

public sealed class SalesModule : IModule
{
    public ModuleDescriptor Descriptor { get; } = new(
        Name: "Sales",
        Schema: "sales",
        BasePath: "/sales",
        Icon: "layers",
        Order: 40,
        Navigation:
        [
            new("Sales orders", "/sales/orders", SalesPermissions.OrdersRead),
            new("Quotes & returns", "/sales/quotes", SalesPermissions.OrdersRead),
            new("Customers", "/sales/customers", SalesPermissions.CustomersRead),
            new("CRM pipeline", "/sales/crm", SalesPermissions.CrmRead)
        ]);

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<SalesDbContext>(configuration, "sales");
        services.AddScoped<ISalesDbContext>(sp => sp.GetRequiredService<SalesDbContext>());

        services.AddValidatorsFromAssemblyContaining<CreateCustomerValidator>();

        services.AddScoped<IRequestHandler<CreateCustomerCommand, Result<CustomerDto>>, CreateCustomerHandler>();
        services.AddScoped<IRequestHandler<GetCustomersQuery, Result<IReadOnlyList<CustomerDto>>>, GetCustomersHandler>();
        services.AddScoped<IRequestHandler<CreateSalesContactCommand, Result<SalesContactDto>>, CreateSalesContactHandler>();
        services.AddScoped<IRequestHandler<GetSalesContactsQuery, Result<IReadOnlyList<SalesContactDto>>>, GetSalesContactsHandler>();
        services.AddScoped<IRequestHandler<CreateSalesOpportunityCommand, Result<SalesOpportunityDto>>, CreateSalesOpportunityHandler>();
        services.AddScoped<IRequestHandler<MoveSalesOpportunityCommand, Result>, MoveSalesOpportunityHandler>();
        services.AddScoped<IRequestHandler<GetSalesOpportunitiesQuery, Result<IReadOnlyList<SalesOpportunityDto>>>, GetSalesOpportunitiesHandler>();

        services.AddScoped<IRequestHandler<CreateSalesOrderCommand, Result<SalesOrderDto>>, CreateSalesOrderHandler>();
        services.AddScoped<IRequestHandler<ConfirmSalesOrderCommand, Result>, ConfirmSalesOrderHandler>();
        services.AddScoped<IRequestHandler<ShipSalesOrderCommand, Result>, ShipSalesOrderHandler>();
        services.AddScoped<IRequestHandler<GetSalesOrdersQuery, Result<IReadOnlyList<SalesOrderDto>>>, GetSalesOrdersHandler>();

        services.AddScoped<IRequestHandler<CreateSalesQuotationCommand, Result<SalesQuotationDto>>, CreateSalesQuotationHandler>();
        services.AddScoped<IRequestHandler<ConvertQuotationToOrderCommand, Result<SalesOrderDto>>, ConvertQuotationToOrderHandler>();
        services.AddScoped<IRequestHandler<GetSalesQuotationsQuery, Result<IReadOnlyList<SalesQuotationDto>>>, GetSalesQuotationsHandler>();
        services.AddScoped<IRequestHandler<CreateRmaCommand, Result<RmaDto>>, CreateRmaHandler>();
        services.AddScoped<IRequestHandler<ApproveRmaCommand, Result<RmaDto>>, ApproveRmaHandler>();
        services.AddScoped<IRequestHandler<GetRmasQuery, Result<IReadOnlyList<RmaDto>>>, GetRmasHandler>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) =>
        endpoints.MapSalesEndpoints();
}
