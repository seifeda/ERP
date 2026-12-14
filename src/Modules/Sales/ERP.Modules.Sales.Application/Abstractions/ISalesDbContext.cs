using ERP.Modules.Sales.Domain.Commercial;
using ERP.Modules.Sales.Domain.Customers;
using ERP.Modules.Sales.Domain.Crm;
using ERP.Modules.Sales.Domain.Orders;
using ERP.SharedKernel.Messaging;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Sales.Application.Abstractions;

public interface ISalesDbContext
{
    DbSet<Customer> Customers { get; }
    DbSet<SalesContact> SalesContacts { get; }
    DbSet<SalesOpportunity> SalesOpportunities { get; }
    DbSet<SalesOrder> SalesOrders { get; }
    DbSet<SalesQuotation> SalesQuotations { get; }
    DbSet<ReturnAuthorization> ReturnAuthorizations { get; }

    void StageIntegrationEvent(IIntegrationEvent integrationEvent);
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
