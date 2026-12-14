using ERP.BuildingBlocks;
using ERP.BuildingBlocks.Modules;
using ERP.Modules.Finance.Application.Abstractions;
using ERP.Modules.Finance.Application.Accounts;
using ERP.Modules.Finance.Application.Banking;
using ERP.Modules.Finance.Application.Controls;
using ERP.Modules.Finance.Application.Invoices;
using ERP.Modules.Finance.Application.Journals;
using ERP.Modules.Finance.Application.Periods;
using ERP.Modules.Finance.Application.Reports;
using ERP.Modules.Finance.Contracts;
using ERP.Modules.Finance.Infrastructure.Endpoints;
using ERP.Modules.Finance.Infrastructure.Persistence;
using ERP.Modules.Finance.Infrastructure.Services;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Modules;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.Modules.Finance.Infrastructure;

public sealed class FinanceModule : IModule
{
    public ModuleDescriptor Descriptor { get; } = new(
        Name: "Finance",
        Schema: "finance",
        BasePath: "/finance",
        Icon: "book",
        Order: 10,
        Navigation:
        [
            new("Chart of accounts", "/finance/accounts", FinancePermissions.AccountsRead),
            new("Journal entries", "/finance/journals", FinancePermissions.JournalsRead),
            new("Invoices & payments", "/finance/invoices", FinancePermissions.InvoicesRead),
            new("Bank reconciliation", "/finance/reconciliation", FinancePermissions.PaymentsWrite),
            new("Trial balance", "/finance/trial-balance", FinancePermissions.ReportsRead),
            new("Financial statements", "/finance/statements", FinancePermissions.ReportsRead),
            new("Tax, budgets & FX", "/finance/controls", FinancePermissions.ReportsRead),
            new("Fiscal periods", "/finance/periods", FinancePermissions.PeriodsRead)
        ]);

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<FinanceDbContext>(configuration, "finance");
        services.AddScoped<IFinanceDbContext>(sp => sp.GetRequiredService<FinanceDbContext>());

        services.AddValidatorsFromAssemblyContaining<CreateAccountValidator>();

        services.AddScoped<IRequestHandler<CreateAccountCommand, Result<AccountDto>>, CreateAccountHandler>();
        services.AddScoped<IRequestHandler<GetChartOfAccountsQuery, Result<IReadOnlyList<AccountDto>>>, GetChartOfAccountsHandler>();
        services.AddScoped<IRequestHandler<SeedStandardChartCommand, Result<int>>, SeedStandardChartHandler>();

        services.AddScoped<IRequestHandler<OpenFiscalPeriodCommand, Result<FiscalPeriodDto>>, OpenFiscalPeriodHandler>();
        services.AddScoped<IRequestHandler<CloseFiscalPeriodCommand, Result>, CloseFiscalPeriodHandler>();
        services.AddScoped<IRequestHandler<GetFiscalPeriodsQuery, Result<IReadOnlyList<FiscalPeriodDto>>>, GetFiscalPeriodsHandler>();
        services.AddScoped<IRequestHandler<GetPeriodCloseChecklistQuery, Result<IReadOnlyList<PeriodCloseChecklistItemDto>>>, GetPeriodCloseChecklistHandler>();
        services.AddScoped<IRequestHandler<CompletePeriodCloseChecklistItemCommand, Result>, CompletePeriodCloseChecklistItemHandler>();

        services.AddScoped<IRequestHandler<CreateJournalEntryCommand, Result<JournalEntryDto>>, CreateJournalEntryHandler>();
        services.AddScoped<IRequestHandler<PostJournalEntryCommand, Result>, PostJournalEntryHandler>();
        services.AddScoped<IRequestHandler<GetJournalEntriesQuery, Result<IReadOnlyList<JournalEntryDto>>>, GetJournalEntriesHandler>();

        services.AddScoped<IRequestHandler<GetTrialBalanceQuery, Result<TrialBalanceReportDto>>, GetTrialBalanceHandler>();
        services.AddScoped<IRequestHandler<GetIncomeStatementQuery, Result<IncomeStatementDto>>, GetIncomeStatementHandler>();
        services.AddScoped<IRequestHandler<GetBalanceSheetQuery, Result<BalanceSheetDto>>, GetBalanceSheetHandler>();

        services.AddScoped<IRequestHandler<CreateInvoiceCommand, Result<InvoiceDto>>, CreateInvoiceHandler>();
        services.AddScoped<IRequestHandler<IssueInvoiceCommand, Result>, IssueInvoiceHandler>();
        services.AddScoped<IRequestHandler<RecordPaymentCommand, Result<PaymentDto>>, RecordPaymentHandler>();
        services.AddScoped<IRequestHandler<GetInvoicesQuery, Result<IReadOnlyList<InvoiceDto>>>, GetInvoicesHandler>();

        services.AddScoped<IRequestHandler<AddBankStatementLineCommand, Result<BankStatementLineDto>>, AddBankStatementLineHandler>();
        services.AddScoped<IRequestHandler<ImportBankStatementCommand, Result<BankStatementImportResultDto>>, ImportBankStatementHandler>();
        services.AddScoped<IRequestHandler<ReconcilePaymentCommand, Result>, ReconcilePaymentHandler>();
        services.AddScoped<IRequestHandler<GetBankReconciliationBoardQuery, Result<BankReconciliationBoardDto>>, GetBankReconciliationBoardHandler>();

        services.AddScoped<IRequestHandler<CreateTaxCodeCommand, Result<TaxCodeDto>>, CreateTaxCodeHandler>();
        services.AddScoped<IRequestHandler<GetTaxCodesQuery, Result<IReadOnlyList<TaxCodeDto>>>, GetTaxCodesHandler>();
        services.AddScoped<IRequestHandler<CalculateTaxQuery, Result<TaxCalculationDto>>, CalculateTaxHandler>();
        services.AddScoped<IRequestHandler<UpsertBudgetLineCommand, Result<BudgetVarianceDto>>, UpsertBudgetLineHandler>();
        services.AddScoped<IRequestHandler<GetBudgetVarianceQuery, Result<IReadOnlyList<BudgetVarianceDto>>>, GetBudgetVarianceHandler>();
        services.AddScoped<IRequestHandler<RecordExchangeRateCommand, Result<ExchangeRateDto>>, RecordExchangeRateHandler>();
        services.AddScoped<IRequestHandler<GetExchangeRatesQuery, Result<IReadOnlyList<ExchangeRateDto>>>, GetExchangeRatesHandler>();
        services.AddScoped<IRequestHandler<ConvertCurrencyQuery, Result<CurrencyConversionDto>>, ConvertCurrencyHandler>();

        services.AddScoped<IFinancePostingContract, FinancePostingContractService>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) =>
        endpoints.MapFinanceEndpoints();
}
