using ERP.BuildingBlocks.Persistence;
using ERP.Modules.Procurement.Application.Abstractions;
using ERP.Modules.Procurement.Domain.Orders;
using ERP.Modules.Procurement.Domain.Requisitions;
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
    public DbSet<SupplierInvoice> SupplierInvoices => Set<SupplierInvoice>();
    public DbSet<PurchaseRequisition> PurchaseRequisitions => Set<PurchaseRequisition>();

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

        modelBuilder.Entity<SupplierInvoice>(b =>
        {
            b.ToTable("supplier_invoices");
            b.HasKey(x => x.Id);
            b.Property(x => x.InvoiceNumber).HasMaxLength(80).IsRequired();
            b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            b.Property(x => x.MatchStatus).HasConversion<string>().HasMaxLength(24).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.VendorId, x.InvoiceNumber }).IsUnique();
            b.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.SupplierInvoiceId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<SupplierInvoiceLine>(b =>
        {
            b.ToTable("supplier_invoice_lines");
            b.HasKey(x => x.Id);
            b.Property(x => x.ItemLabel).HasMaxLength(200).IsRequired();
            b.Property(x => x.Quantity).HasPrecision(19, 4);
            b.Property(x => x.UnitPrice).HasPrecision(19, 4);
            b.Property(x => x.ReceivedQuantityAvailable).HasPrecision(19, 4);
            b.Property(x => x.ExpectedUnitPrice).HasPrecision(19, 4);
        });

        modelBuilder.Entity<PurchaseRequisition>(b =>
        {
            b.ToTable("purchase_requisitions");
            b.HasKey(x => x.Id);
            b.Property(x => x.RequisitionNumber).HasMaxLength(40).IsRequired();
            b.Property(x => x.Department).HasMaxLength(120).IsRequired();
            b.Property(x => x.Justification).HasMaxLength(500);
            b.Property(x => x.ApprovedBy).HasMaxLength(128);
            b.HasIndex(x => new { x.TenantId, x.RequisitionNumber }).IsUnique();
            b.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.PurchaseRequisitionId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<PurchaseRequisitionLine>(b =>
        {
            b.ToTable("purchase_requisition_lines");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.ItemLabel).HasMaxLength(200).IsRequired();
            b.Property(x => x.Quantity).HasPrecision(19, 4);
            b.Property(x => x.EstimatedUnitPrice).HasPrecision(19, 4);
        });
    }
}
