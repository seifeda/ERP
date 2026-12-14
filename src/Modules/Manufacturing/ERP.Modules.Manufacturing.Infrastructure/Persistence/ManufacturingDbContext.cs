using ERP.BuildingBlocks.Persistence;
using ERP.Modules.Manufacturing.Application.Abstractions;
using ERP.Modules.Manufacturing.Domain.Production;
using ERP.SharedKernel.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Manufacturing.Infrastructure.Persistence;

public sealed class ManufacturingDbContext(
    DbContextOptions<ManufacturingDbContext> options,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ModuleDbContext(options, tenantContext, currentUser, clock), IManufacturingDbContext
{
    protected override string Schema => "manufacturing";

    public DbSet<WorkCenter> WorkCenters => Set<WorkCenter>();
    public DbSet<Bom> Boms => Set<Bom>();
    public DbSet<ProductionOrder> ProductionOrders => Set<ProductionOrder>();
    public DbSet<ShopFloorLog> ShopFloorLogs => Set<ShopFloorLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<WorkCenter>(b =>
        {
            b.ToTable("work_centers");
            b.HasKey(x => x.Id);
            b.Property(x => x.Code).HasMaxLength(32).IsRequired();
            b.Property(x => x.Name).HasMaxLength(150).IsRequired();
            b.Property(x => x.CapacityPerHour).HasPrecision(10, 2);
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        });

        modelBuilder.Entity<Bom>(b =>
        {
            b.ToTable("boms");
            b.HasKey(x => x.Id);
            b.Property(x => x.Code).HasMaxLength(40).IsRequired();
            b.Property(x => x.ProductLabel).HasMaxLength(200).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            b.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.BomId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<BomLine>(b =>
        {
            b.ToTable("bom_lines");
            b.HasKey(x => x.Id);
            b.Property(x => x.ComponentLabel).HasMaxLength(200).IsRequired();
            b.Property(x => x.QtyRequired).HasPrecision(19, 4);
        });

        modelBuilder.Entity<ProductionOrder>(b =>
        {
            b.ToTable("production_orders");
            b.HasKey(x => x.Id);
            b.Property(x => x.OrderNumber).HasMaxLength(40).IsRequired();
            b.Property(x => x.TargetQty).HasPrecision(19, 4);
            b.Property(x => x.CompletedQty).HasPrecision(19, 4);
            b.Property(x => x.ScrapQty).HasPrecision(19, 4);
            b.HasIndex(x => new { x.TenantId, x.OrderNumber }).IsUnique();
        });

        modelBuilder.Entity<ShopFloorLog>(b =>
        {
            b.ToTable("shop_floor_logs");
            b.HasKey(x => x.Id);
            b.Property(x => x.OperatorName).HasMaxLength(150).IsRequired();
            b.Property(x => x.LaborHours).HasPrecision(10, 2);
            b.Property(x => x.MachineHours).HasPrecision(10, 2);
            b.Property(x => x.Notes).HasMaxLength(400);
            b.HasIndex(x => new { x.TenantId, x.ProductionOrderId });
        });
    }
}
