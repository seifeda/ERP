using ERP.Modules.Manufacturing.Domain.Production;
using ERP.SharedKernel.Messaging;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Manufacturing.Application.Abstractions;

public interface IManufacturingDbContext
{
    DbSet<WorkCenter> WorkCenters { get; }
    DbSet<Bom> Boms { get; }
    DbSet<ProductionOrder> ProductionOrders { get; }
    DbSet<ShopFloorLog> ShopFloorLogs { get; }

    void StageIntegrationEvent(IIntegrationEvent integrationEvent);
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
