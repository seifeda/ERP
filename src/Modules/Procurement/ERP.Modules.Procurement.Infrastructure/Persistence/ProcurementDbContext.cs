using ERP.BuildingBlocks.Persistence;
using ERP.Modules.Procurement.Application.Abstractions;
using ERP.Modules.Procurement.Domain.Orders;
using ERP.Modules.Procurement.Domain.Vendors;
using ERP.SharedKernel.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Procurement.Infrastructure.Persistence;

public sealed class ProcurementDbContext(
    DbContextOptions<ProcurementDbContext> options,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ModuleDbContext(options, tenantContext, currentUser, clock), IProcurementDbContext
{
    protected override string Schema => "procurement";

    public DbSet<Vendor> Vendors => Set<Vendor>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<GoodsReceipt> GoodsReceipts => Set<GoodsReceipt>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Vendor>(b =>
        {
            b.ToTable("vendors");
            b.HasKey(x => x.Id);
            b.Property(x => x.Code).HasMaxLength(32).IsRequired();
            b.Property(x => x.Name).HasMaxLength(200).IsRequired();
            b.Property(x => x.TaxId).HasMaxLength(64);
            b.Property(x => x.Email).HasMaxLength(200);
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        });

        modelBuilder.Entity<PurchaseOrder>(b =>
        {
            b.ToTable("purchase_orders");
            b.HasKey(x => x.Id);
            b.Property(x => x.PoNumber).HasMaxLength(40).IsRequired();
            b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            b.Property(x => x.ApprovedBy).HasMaxLength(120);
            b.HasIndex(x => new { x.TenantId, x.PoNumber }).IsUnique();
            b.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<PurchaseOrderLine>(b =>
        {
            b.ToTable("po_lines");
            b.HasKey(x => x.Id);
            b.Property(x => x.ItemLabel).HasMaxLength(200).IsRequired();
            b.Property(x => x.Quantity).HasPrecision(19, 4);
            b.Property(x => x.ReceivedQuantity).HasPrecision(19, 4);
            b.Property(x => x.UnitPrice).HasPrecision(19, 4);
        });

        modelBuilder.Entity<GoodsReceipt>(b =>
        {
            b.ToTable("goods_receipts");
            b.HasKey(x => x.Id);
            b.Property(x => x.ReceiptNumber).HasMaxLength(40).IsRequired();
            b.Property(x => x.QuantityReceived).HasPrecision(19, 4);
            b.Property(x => x.TotalValue).HasPrecision(19, 4);
            b.HasIndex(x => new { x.TenantId, x.ReceiptNumber }).IsUnique();
        });
    }
}
