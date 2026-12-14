using ERP.Modules.Inventory.Domain.Stock;
using ERP.Modules.Inventory.Domain.Warehouses;
using ERP.SharedKernel.Messaging;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Inventory.Application.Abstractions;

public interface IInventoryDbContext
{
    DbSet<Warehouse> Warehouses { get; }
    DbSet<StockItem> StockItems { get; }
    DbSet<StockBalance> StockBalances { get; }
    DbSet<StockMovement> StockMovements { get; }
    DbSet<StockSerial> StockSerials { get; }
    DbSet<StockReservation> StockReservations { get; }
    DbSet<CycleCount> CycleCounts { get; }
    DbSet<CycleCountLine> CycleCountLines { get; }
    DbSet<PickWave> PickWaves { get; }
    DbSet<PickWaveLine> PickWaveLines { get; }
    DbSet<StockTransfer> StockTransfers { get; }
    DbSet<ItemValuation> ItemValuations { get; }

    void StageIntegrationEvent(IIntegrationEvent integrationEvent);
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
