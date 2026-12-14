using ERP.BuildingBlocks.Persistence;
using ERP.Modules.Finance.Application.Abstractions;
using ERP.Modules.Finance.Domain.Accounts;
using ERP.Modules.Finance.Domain.Banking;
using ERP.Modules.Finance.Domain.Controls;
using ERP.Modules.Finance.Domain.Invoices;
using ERP.Modules.Finance.Domain.Journals;
using ERP.Modules.Finance.Domain.Periods;
using ERP.SharedKernel.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Finance.Infrastructure.Persistence;

public sealed class FinanceDbContext(
    DbContextOptions<FinanceDbContext> options,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ModuleDbContext(options, tenantContext, currentUser, clock), IFinanceDbContext
{
    protected override string Schema => "finance";

    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<FiscalPeriod> FiscalPeriods => Set<FiscalPeriod>();
    public DbSet<PeriodCloseChecklistItem> PeriodCloseChecklistItems => Set<PeriodCloseChecklistItem>();
    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();
    public DbSet<JournalLine> JournalLines => Set<JournalLine>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<BankStatementLine> BankStatementLines => Set<BankStatementLine>();
    public DbSet<TaxCode> TaxCodes => Set<TaxCode>();
    public DbSet<BudgetLine> BudgetLines => Set<BudgetLine>();
    public DbSet<ExchangeRate> ExchangeRates => Set<ExchangeRate>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Account>(b =>
        {
            b.ToTable("accounts");
            b.HasKey(x => x.Id);
            b.Property(x => x.Code).HasMaxLength(32).IsRequired();
            b.Property(x => x.Name).HasMaxLength(200).IsRequired();
            b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        });

        modelBuilder.Entity<FiscalPeriod>(b =>
        {
            b.ToTable("fiscal_periods");
            b.HasKey(x => x.Id);
            b.Property(x => x.ClosedBy).HasMaxLength(120);
            b.HasIndex(x => new { x.TenantId, x.Year, x.Month }).IsUnique();
        });

        modelBuilder.Entity<PeriodCloseChecklistItem>(b =>
        {
            b.ToTable("period_close_checklist_items");
            b.HasKey(x => x.Id);
            b.Property(x => x.Title).HasMaxLength(250).IsRequired();
            b.Property(x => x.CompletedBy).HasMaxLength(200);
            b.HasOne<FiscalPeriod>().WithMany().HasForeignKey(x => x.FiscalPeriodId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => new { x.TenantId, x.FiscalPeriodId, x.SortOrder }).IsUnique();
        });

        modelBuilder.Entity<JournalEntry>(b =>
        {
            b.ToTable("journal_entries");
            b.HasKey(x => x.Id);
            b.Property(x => x.EntryNumber).HasMaxLength(40).IsRequired();
            b.Property(x => x.Reference).HasMaxLength(120).IsRequired();
            b.Property(x => x.Description).HasMaxLength(500);
            b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            b.Property(x => x.PostedBy).HasMaxLength(120);
            b.HasIndex(x => new { x.TenantId, x.EntryNumber }).IsUnique();

            b.HasMany(x => x.Lines)
                .WithOne()
                .HasForeignKey(l => l.JournalEntryId)
                .OnDelete(DeleteBehavior.Cascade);

            b.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<JournalLine>(b =>
        {
            b.ToTable("journal_lines");
            b.HasKey(x => x.Id);
            b.Property(x => x.Debit).HasPrecision(19, 4);
            b.Property(x => x.Credit).HasPrecision(19, 4);
            b.Property(x => x.Description).HasMaxLength(300);
            b.Property(x => x.CostCenterCode).HasMaxLength(40);
            b.HasIndex(x => x.AccountId);
        });

        modelBuilder.Entity<Invoice>(b =>
        {
            b.ToTable("invoices");
            b.HasKey(x => x.Id);
            b.Property(x => x.InvoiceNumber).HasMaxLength(40).IsRequired();
            b.Property(x => x.PartyName).HasMaxLength(200).IsRequired();
            b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            b.Property(x => x.TotalAmount).HasPrecision(19, 4);
            b.Property(x => x.PaidAmount).HasPrecision(19, 4);
            b.Property(x => x.Notes).HasMaxLength(500);
            b.HasIndex(x => new { x.TenantId, x.InvoiceNumber }).IsUnique();
        });

        modelBuilder.Entity<Payment>(b =>
        {
            b.ToTable("payments");
            b.HasKey(x => x.Id);
            b.Property(x => x.PaymentNumber).HasMaxLength(40).IsRequired();
            b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            b.Property(x => x.Amount).HasPrecision(19, 4);
            b.Property(x => x.Reference).HasMaxLength(120);
            b.HasIndex(x => new { x.TenantId, x.PaymentNumber }).IsUnique();
            b.HasIndex(x => x.InvoiceId);
        });

        modelBuilder.Entity<BankStatementLine>(b =>
        {
            b.ToTable("bank_statement_lines");
            b.HasKey(x => x.Id);
            b.Property(x => x.BankAccountCode).HasMaxLength(32).IsRequired();
            b.Property(x => x.Description).HasMaxLength(250).IsRequired();
            b.Property(x => x.Reference).HasMaxLength(120);
            b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            b.Property(x => x.Amount).HasPrecision(19, 4);
            b.HasIndex(x => new { x.TenantId, x.StatementDate });
        });

        modelBuilder.Entity<TaxCode>(b =>
        {
            b.ToTable("tax_codes");
            b.HasKey(x => x.Id);
            b.Property(x => x.Code).HasMaxLength(32).IsRequired();
            b.Property(x => x.Name).HasMaxLength(150).IsRequired();
            b.Property(x => x.RatePercent).HasPrecision(9, 4);
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        });

        modelBuilder.Entity<BudgetLine>(b =>
        {
            b.ToTable("budget_lines");
            b.HasKey(x => x.Id);
            b.Property(x => x.CostCenterCode).HasMaxLength(40).IsRequired();
            b.Property(x => x.BudgetAmount).HasPrecision(19, 4);
            b.Property(x => x.Notes).HasMaxLength(300);
            b.HasIndex(x => new { x.TenantId, x.FiscalYear, x.AccountId, x.CostCenterCode }).IsUnique();
        });

        modelBuilder.Entity<ExchangeRate>(b =>
        {
            b.ToTable("exchange_rates");
            b.HasKey(x => x.Id);
            b.Property(x => x.FromCurrency).HasMaxLength(3).IsRequired();
            b.Property(x => x.ToCurrency).HasMaxLength(3).IsRequired();
            b.Property(x => x.Rate).HasPrecision(19, 6);
            b.HasIndex(x => new { x.TenantId, x.FromCurrency, x.ToCurrency, x.EffectiveDate });
        });
    }
}
