using ERP.Modules.SupplyChain.Domain.Logistics;
using ERP.SharedKernel.Messaging;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.SupplyChain.Application.Abstractions;

public interface ISupplyChainDbContext
{
    DbSet<Carrier> Carriers { get; }
    DbSet<Shipment> Shipments { get; }
    DbSet<SupplierScorecard> SupplierScorecards { get; }

    void StageIntegrationEvent(IIntegrationEvent integrationEvent);
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
