using ERP.BuildingBlocks.Persistence;
using ERP.Modules.Inventory.Application.Abstractions;
using ERP.Modules.Inventory.Domain.Stock;
using ERP.Modules.Inventory.Domain.Warehouses;
using ERP.SharedKernel.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Inventory.Infrastructure.Persistence;

public sealed class InventoryDbContext(
    DbContextOptions<InventoryDbContext> options,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ModuleDbContext(options, tenantContext, currentUser, clock), IInventoryDbContext
{
    protected override string Schema => "inventory";

    public DbSet<Warehouse> Warehouses => Set<Warehouse>();
    public DbSet<StockItem> StockItems => Set<StockItem>();
    public DbSet<StockBalance> StockBalances => Set<StockBalance>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<StockSerial> StockSerials => Set<StockSerial>();
    public DbSet<StockReservation> StockReservations => Set<StockReservation>();
    public DbSet<CycleCount> CycleCounts => Set<CycleCount>();
    public DbSet<CycleCountLine> CycleCountLines => Set<CycleCountLine>();
    public DbSet<PickWave> PickWaves => Set<PickWave>();
    public DbSet<PickWaveLine> PickWaveLines => Set<PickWaveLine>();
    public DbSet<StockTransfer> StockTransfers => Set<StockTransfer>();
    public DbSet<ItemValuation> ItemValuations => Set<ItemValuation>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Warehouse>(b =>
        {
            b.ToTable("warehouses");
            b.HasKey(x => x.Id);
            b.Property(x => x.Code).HasMaxLength(32).IsRequired();
            b.Property(x => x.Name).HasMaxLength(150).IsRequired();
            b.Property(x => x.Address).HasMaxLength(300);
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        });

        modelBuilder.Entity<StockItem>(b =>
        {
            b.ToTable("stock_items");
            b.HasKey(x => x.Id);
            b.Property(x => x.Sku).HasMaxLength(50).IsRequired();
            b.Property(x => x.Name).HasMaxLength(200).IsRequired();
            b.Property(x => x.Uom).HasMaxLength(16).IsRequired();
            b.Property(x => x.BarcodeValue).HasMaxLength(64);
            b.Property(x => x.IsSerialTracked).IsRequired();
            b.Property(x => x.ReorderPoint).HasPrecision(19, 4);
            b.HasIndex(x => new { x.TenantId, x.Sku }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.BarcodeValue }).IsUnique().HasFilter("barcode_value IS NOT NULL");
        });

        modelBuilder.Entity<StockSerial>(b =>
        {
            b.ToTable("stock_serials");
            b.HasKey(x => x.Id);
            b.Property(x => x.SerialNumber).HasMaxLength(100).IsRequired();
            b.Property(x => x.RfidEpc).HasMaxLength(128);
            b.Property(x => x.BinCode).HasMaxLength(32).IsRequired();
            b.Property(x => x.LotNumber).HasMaxLength(64);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            b.Property(x => x.ReservationReference).HasMaxLength(120);
            b.Property(x => x.ReceivedReference).HasMaxLength(120).IsRequired();
            b.Property(x => x.IssuedReference).HasMaxLength(120);
            b.HasIndex(x => new { x.TenantId, x.StockItemId, x.SerialNumber }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.RfidEpc }).IsUnique().HasFilter("rfid_epc IS NOT NULL");
            b.HasIndex(x => new { x.TenantId, x.WarehouseId, x.Status, x.StockItemId });
        });

        modelBuilder.Entity<StockReservation>(b =>
        {
            b.ToTable("stock_reservations");
            b.HasKey(x => x.Id);
            b.Property(x => x.Reference).HasMaxLength(120).IsRequired();
            b.Property(x => x.Quantity).HasPrecision(19, 4);
            b.Property(x => x.PickedQuantity).HasPrecision(19, 4);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            b.Property(x => x.SerialNumbers).HasColumnType("text");
            b.HasIndex(x => new { x.TenantId, x.Reference, x.WarehouseId, x.Status });
            b.HasOne<StockBalance>().WithMany().HasForeignKey(x => x.StockBalanceId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<StockBalance>(b =>
        {
            b.ToTable("stock_balances");
            b.HasKey(x => x.Id);
            b.Property(x => x.BinCode).HasMaxLength(32).IsRequired();
            b.Property(x => x.LotNumber).HasMaxLength(64);
            b.HasIndex(x => new { x.TenantId, x.StockItemId, x.LotNumber, x.ExpirationDate });
            b.Property(x => x.QtyOnHand).HasPrecision(19, 4);
            b.Property(x => x.QtyReserved).HasPrecision(19, 4);
            b.HasIndex(x => new { x.TenantId, x.StockItemId, x.WarehouseId, x.BinCode, x.LotNumber }).IsUnique();
        });

        modelBuilder.Entity<StockMovement>(b =>
        {
            b.ToTable("stock_movements");
            b.HasKey(x => x.Id);
            b.Property(x => x.Quantity).HasPrecision(19, 4);
            b.Property(x => x.LotNumber).HasMaxLength(64);
            b.Property(x => x.ExpirationDate);
            b.Property(x => x.Reference).HasMaxLength(120).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.MovedAt });
        });

        modelBuilder.Entity<CycleCount>(b =>
        {
            b.ToTable("cycle_counts");
            b.HasKey(x => x.Id);
            b.Property(x => x.Number).HasMaxLength(40).IsRequired();
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            b.Property(x => x.PostedBy).HasMaxLength(200);
            b.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.WarehouseId, x.Status });
        });

        modelBuilder.Entity<CycleCountLine>(b =>
        {
            b.ToTable("cycle_count_lines");
            b.HasKey(x => x.Id);
            b.Property(x => x.BinCode).HasMaxLength(32).IsRequired();
            b.Property(x => x.LotNumber).HasMaxLength(64);
            b.Property(x => x.ExpectedQuantity).HasPrecision(19, 4);
            b.Property(x => x.ExpectedReservedQuantity).HasPrecision(19, 4);
            b.Property(x => x.CountedQuantity).HasPrecision(19, 4);
            b.Property(x => x.ExpectedSerialNumbers).HasColumnType("text");
            b.Property(x => x.CountedSerialNumbers).HasColumnType("text");
            b.HasOne<CycleCount>().WithMany().HasForeignKey(x => x.CycleCountId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<StockBalance>().WithMany().HasForeignKey(x => x.StockBalanceId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.CycleCountId, x.StockBalanceId }).IsUnique();
        });

        modelBuilder.Entity<PickWave>(b =>
        {
            b.ToTable("pick_waves");
            b.HasKey(x => x.Id);
            b.Property(x => x.Number).HasMaxLength(40).IsRequired();
            b.Property(x => x.Reference).HasMaxLength(120).IsRequired();
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            b.Property(x => x.IsReservationPick).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.WarehouseId, x.Status });
        });

        modelBuilder.Entity<PickWaveLine>(b =>
        {
            b.ToTable("pick_wave_lines");
            b.HasKey(x => x.Id);
            b.Property(x => x.BinCode).HasMaxLength(32).IsRequired();
            b.Property(x => x.LotNumber).HasMaxLength(64);
            b.Property(x => x.SuggestedQuantity).HasPrecision(19, 4);
            b.Property(x => x.PickedQuantity).HasPrecision(19, 4);
            b.Property(x => x.SuggestedSerialNumbers).HasColumnType("text");
            b.Property(x => x.PickedSerialNumbers).HasColumnType("text");
            b.HasOne<StockReservation>().WithMany().HasForeignKey(x => x.StockReservationId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<PickWave>().WithMany().HasForeignKey(x => x.PickWaveId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<StockBalance>().WithMany().HasForeignKey(x => x.StockBalanceId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.PickWaveId });
        });

        modelBuilder.Entity<StockTransfer>(b =>
        {
            b.ToTable("stock_transfers");
            b.HasKey(x => x.Id);
            b.Property(x => x.TransferNumber).HasMaxLength(40).IsRequired();
            b.Property(x => x.Quantity).HasPrecision(19, 4);
            b.HasIndex(x => new { x.TenantId, x.TransferNumber }).IsUnique();
        });

        modelBuilder.Entity<ItemValuation>(b =>
        {
            b.ToTable("item_valuations");
            b.HasKey(x => x.Id);
            b.Property(x => x.WeightedAvgUnitCost).HasPrecision(19, 4);
            b.Property(x => x.ValuedQuantity).HasPrecision(19, 4);
            b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.StockItemId }).IsUnique();
        });
    }
}
