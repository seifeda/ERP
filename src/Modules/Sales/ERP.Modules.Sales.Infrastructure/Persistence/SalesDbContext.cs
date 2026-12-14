using ERP.BuildingBlocks.Persistence;
using ERP.Modules.Sales.Application.Abstractions;
using ERP.Modules.Sales.Domain.Commercial;
using ERP.Modules.Sales.Domain.Customers;
using ERP.Modules.Sales.Domain.Crm;
using ERP.Modules.Sales.Domain.Orders;
using ERP.SharedKernel.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Sales.Infrastructure.Persistence;

public sealed class SalesDbContext(
    DbContextOptions<SalesDbContext> options,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ModuleDbContext(options, tenantContext, currentUser, clock), ISalesDbContext
{
    protected override string Schema => "sales";

    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<SalesContact> SalesContacts => Set<SalesContact>();
    public DbSet<SalesOpportunity> SalesOpportunities => Set<SalesOpportunity>();
    public DbSet<SalesOrder> SalesOrders => Set<SalesOrder>();
    public DbSet<SalesQuotation> SalesQuotations => Set<SalesQuotation>();
    public DbSet<ReturnAuthorization> ReturnAuthorizations => Set<ReturnAuthorization>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Customer>(b =>
        {
            b.ToTable("customers");
            b.HasKey(x => x.Id);
            b.Property(x => x.Code).HasMaxLength(32).IsRequired();
            b.Property(x => x.Name).HasMaxLength(200).IsRequired();
            b.Property(x => x.CreditLimit).HasPrecision(19, 4);
            b.Property(x => x.CurrentExposure).HasPrecision(19, 4);
            b.Property(x => x.PaymentTerms).HasMaxLength(32).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        });

        modelBuilder.Entity<SalesContact>(b =>
        {
            b.ToTable("contacts"); b.HasKey(x => x.Id);
            b.Property(x => x.FullName).HasMaxLength(200).IsRequired();
            b.Property(x => x.JobTitle).HasMaxLength(120); b.Property(x => x.Email).HasMaxLength(254); b.Property(x => x.Phone).HasMaxLength(40);
            b.HasIndex(x => new { x.TenantId, x.CustomerId });
        });

        modelBuilder.Entity<SalesOpportunity>(b =>
        {
            b.ToTable("opportunities"); b.HasKey(x => x.Id);
            b.Property(x => x.Name).HasMaxLength(200).IsRequired(); b.Property(x => x.Amount).HasPrecision(19, 4);
            b.Property(x => x.Stage).HasConversion<string>().HasMaxLength(24); b.Property(x => x.LossReason).HasMaxLength(500);
            b.HasIndex(x => new { x.TenantId, x.Stage, x.ExpectedCloseDate });
        });

        modelBuilder.Entity<SalesOrder>(b =>
        {
            b.ToTable("orders");
            b.HasKey(x => x.Id);
            b.Property(x => x.OrderNumber).HasMaxLength(40).IsRequired();
            b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.OrderNumber }).IsUnique();
            b.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.SalesOrderId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<SalesOrderLine>(b =>
        {
            b.ToTable("order_lines");
            b.HasKey(x => x.Id);
            b.Property(x => x.ItemLabel).HasMaxLength(200).IsRequired();
            b.Property(x => x.Quantity).HasPrecision(19, 4);
            b.Property(x => x.UnitPrice).HasPrecision(19, 4);
            b.Property(x => x.DiscountPct).HasPrecision(5, 2);
        });

        modelBuilder.Entity<SalesQuotation>(b =>
        {
            b.ToTable("quotations");
            b.HasKey(x => x.Id);
            b.Property(x => x.QuoteNumber).HasMaxLength(40).IsRequired();
            b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.QuoteNumber }).IsUnique();
            b.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.SalesQuotationId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<SalesQuotationLine>(b =>
        {
            b.ToTable("quotation_lines");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.ItemLabel).HasMaxLength(200).IsRequired();
            b.Property(x => x.Quantity).HasPrecision(19, 4);
            b.Property(x => x.UnitPrice).HasPrecision(19, 4);
            b.Property(x => x.DiscountPct).HasPrecision(5, 2);
        });

        modelBuilder.Entity<ReturnAuthorization>(b =>
        {
            b.ToTable("return_authorizations");
            b.HasKey(x => x.Id);
            b.Property(x => x.RmaNumber).HasMaxLength(40).IsRequired();
            b.Property(x => x.Reason).HasMaxLength(400).IsRequired();
            b.Property(x => x.CreditAmount).HasPrecision(19, 4);
            b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.RmaNumber }).IsUnique();
        });
    }
}
