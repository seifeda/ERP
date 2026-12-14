using ERP.BuildingBlocks.Persistence;
using ERP.Modules.SupplyChain.Application.Abstractions;
using ERP.Modules.SupplyChain.Domain.Logistics;
using ERP.SharedKernel.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.SupplyChain.Infrastructure.Persistence;

public sealed class SupplyChainDbContext(
    DbContextOptions<SupplyChainDbContext> options,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ModuleDbContext(options, tenantContext, currentUser, clock), ISupplyChainDbContext
{
    protected override string Schema => "supplychain";

    public DbSet<Carrier> Carriers => Set<Carrier>();
    public DbSet<Shipment> Shipments => Set<Shipment>();
    public DbSet<SupplierScorecard> SupplierScorecards => Set<SupplierScorecard>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Carrier>(b =>
        {
            b.ToTable("carriers");
            b.HasKey(x => x.Id);
            b.Property(x => x.Name).HasMaxLength(150).IsRequired();
            b.Property(x => x.ScacCode).HasMaxLength(16).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.ScacCode }).IsUnique();
        });

        modelBuilder.Entity<Shipment>(b =>
        {
            b.ToTable("shipments");
            b.HasKey(x => x.Id);
            b.Property(x => x.TrackingNumber).HasMaxLength(64).IsRequired();
            b.Property(x => x.Origin).HasMaxLength(120).IsRequired();
            b.Property(x => x.Destination).HasMaxLength(120).IsRequired();
            b.Property(x => x.FreightCost).HasPrecision(19, 4);
            b.Property(x => x.CustomsDuty).HasPrecision(19, 4);
            b.Property(x => x.InsuranceCost).HasPrecision(19, 4);
            b.HasIndex(x => new { x.TenantId, x.TrackingNumber }).IsUnique();
        });

        modelBuilder.Entity<SupplierScorecard>(b =>
        {
            b.ToTable("supplier_scorecards");
            b.HasKey(x => x.Id);
            b.Property(x => x.VendorCode).HasMaxLength(40).IsRequired();
            b.Property(x => x.VendorName).HasMaxLength(150).IsRequired();
            b.Property(x => x.PeriodLabel).HasMaxLength(32).IsRequired();
            b.Property(x => x.OnTimeDeliveryPct).HasPrecision(5, 2);
            b.Property(x => x.QualityPassRatePct).HasPrecision(5, 2);
            b.HasIndex(x => new { x.TenantId, x.VendorCode, x.PeriodLabel });
        });
    }
}
