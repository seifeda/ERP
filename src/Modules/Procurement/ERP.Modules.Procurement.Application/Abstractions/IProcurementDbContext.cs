using ERP.Modules.Procurement.Domain.Orders;
using ERP.Modules.Procurement.Domain.Requisitions;
using ERP.Modules.Procurement.Domain.Vendors;
using ERP.SharedKernel.Messaging;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Procurement.Application.Abstractions;

public interface IProcurementDbContext
{
    DbSet<Vendor> Vendors { get; }
    DbSet<PurchaseOrder> PurchaseOrders { get; }
    DbSet<GoodsReceipt> GoodsReceipts { get; }
    DbSet<SupplierInvoice> SupplierInvoices { get; }
    DbSet<PurchaseRequisition> PurchaseRequisitions { get; }

    void StageIntegrationEvent(IIntegrationEvent integrationEvent);
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
