using ERP.Modules.Finance.Domain.Accounts;
using ERP.Modules.Finance.Domain.Banking;
using ERP.Modules.Finance.Domain.Controls;
using ERP.Modules.Finance.Domain.Invoices;
using ERP.Modules.Finance.Domain.Journals;
using ERP.Modules.Finance.Domain.Periods;
using ERP.SharedKernel.Messaging;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Finance.Application.Abstractions;

public interface IFinanceDbContext
{
    DbSet<Account> Accounts { get; }
    DbSet<FiscalPeriod> FiscalPeriods { get; }
    DbSet<PeriodCloseChecklistItem> PeriodCloseChecklistItems { get; }
    DbSet<JournalEntry> JournalEntries { get; }
    DbSet<JournalLine> JournalLines { get; }
    DbSet<Invoice> Invoices { get; }
    DbSet<Payment> Payments { get; }
    DbSet<BankStatementLine> BankStatementLines { get; }
    DbSet<TaxCode> TaxCodes { get; }
    DbSet<BudgetLine> BudgetLines { get; }
    DbSet<ExchangeRate> ExchangeRates { get; }

    void StageIntegrationEvent(IIntegrationEvent integrationEvent);
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
