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
            b.Property(x => x.ReorderPoint).HasPrecision(19, 4);
            b.HasIndex(x => new { x.TenantId, x.Sku }).IsUnique();
        });

        modelBuilder.Entity<StockBalance>(b =>
        {
            b.ToTable("stock_balances");
            b.HasKey(x => x.Id);
            b.Property(x => x.BinCode).HasMaxLength(32).IsRequired();
            b.Property(x => x.LotNumber).HasMaxLength(64);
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
            b.Property(x => x.Reference).HasMaxLength(120).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.MovedAt });
        });
    }
}
