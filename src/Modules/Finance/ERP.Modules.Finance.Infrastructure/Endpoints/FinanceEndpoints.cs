using ERP.BuildingBlocks.Web;
using ERP.Modules.Finance.Application.Accounts;
using ERP.Modules.Finance.Application.Banking;
using ERP.Modules.Finance.Application.Controls;
using ERP.Modules.Finance.Application.Invoices;
using ERP.Modules.Finance.Application.Journals;
using ERP.Modules.Finance.Application.Periods;
using ERP.Modules.Finance.Application.Reports;
using ERP.Modules.Finance.Contracts;
using ERP.Modules.Finance.Domain.Accounts;
using ERP.Modules.Finance.Domain.Invoices;
using ERP.Modules.Finance.Domain.Journals;
using ERP.SharedKernel.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ERP.Modules.Finance.Infrastructure.Endpoints;

public static class FinanceEndpoints
{
    public static void MapFinanceEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/finance")
            .WithTags("Finance");

        // Chart of Accounts
        group.MapGet("/accounts", async (
            string? search,
            AccountType? type,
            ISender sender,
            CancellationToken ct,
            bool activeOnly = false) =>
        {
            var result = await sender.Send(new GetChartOfAccountsQuery(search, type, activeOnly), ct);
            return result.ToHttpResult();
        })
        .WithName("GetChartOfAccounts")
        .WithSummary("List accounts in the Chart of Accounts")
        .RequirePermission(FinancePermissions.AccountsRead);

        group.MapPost("/accounts", async (
            CreateAccountCommand command,
            ISender sender,
            CancellationToken ct) =>
        {
            var result = await sender.Send(command, ct);
            return result.ToCreatedHttpResult(dto => $"/api/v1/finance/accounts/{dto.Id}");
        })
        .WithName("CreateAccount")
        .WithSummary("Create a GL account")
        .RequirePermission(FinancePermissions.AccountsWrite);

        group.MapPost("/accounts/seed-standard", async (
            SeedStandardChartCommand? command,
            ISender sender,
            CancellationToken ct) =>
        {
            var result = await sender.Send(command ?? new SeedStandardChartCommand(), ct);
            return result.ToHttpResult();
        })
        .WithName("SeedStandardChart")
        .WithSummary("Seed a standard Chart of Accounts for the current tenant")
        .RequirePermission(FinancePermissions.AccountsWrite);

        // Fiscal Periods
        group.MapGet("/periods", async (ISender sender, CancellationToken ct) =>
        {
            var result = await sender.Send(new GetFiscalPeriodsQuery(), ct);
            return result.ToHttpResult();
        })
        .WithName("GetFiscalPeriods")
        .WithSummary("List fiscal periods")
        .RequirePermission(FinancePermissions.PeriodsRead);

        group.MapPost("/periods", async (
            OpenFiscalPeriodCommand command,
            ISender sender,
            CancellationToken ct) =>
        {
            var result = await sender.Send(command, ct);
            return result.ToCreatedHttpResult(dto => $"/api/v1/finance/periods/{dto.Id}");
        })
        .WithName("OpenFiscalPeriod")
        .WithSummary("Open or reopen a fiscal period")
        .RequirePermission(FinancePermissions.PeriodsManage);

        group.MapGet("/periods/{id:guid}/checklist", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetPeriodCloseChecklistQuery(id), ct)).ToHttpResult())
        .WithName("GetPeriodCloseChecklist")
        .RequirePermission(FinancePermissions.PeriodsRead);

        group.MapPost("/periods/checklist/{itemId:guid}/complete", async (Guid itemId, ISender sender, CancellationToken ct) =>
            (await sender.Send(new CompletePeriodCloseChecklistItemCommand(itemId), ct)).ToHttpResult())
        .WithName("CompletePeriodCloseChecklistItem")
        .RequirePermission(FinancePermissions.PeriodsManage);

        group.MapPost("/periods/{id:guid}/close", async (
            Guid id,
            ISender sender,
            CancellationToken ct) =>
        {
            var result = await sender.Send(new CloseFiscalPeriodCommand(id), ct);
            return result.ToHttpResult();
        })
        .WithName("CloseFiscalPeriod")
        .WithSummary("Close a fiscal period")
        .RequirePermission(FinancePermissions.PeriodsManage);

        // Journal Entries
        group.MapGet("/journals", async (
            JournalStatus? status,
            ISender sender,
            CancellationToken ct) =>
        {
            var result = await sender.Send(new GetJournalEntriesQuery(status), ct);
            return result.ToHttpResult();
        })
        .WithName("GetJournalEntries")
        .WithSummary("List journal entries")
        .RequirePermission(FinancePermissions.JournalsRead);

        group.MapPost("/journals", async (
            CreateJournalEntryCommand command,
            ISender sender,
            CancellationToken ct) =>
        {
            var result = await sender.Send(command, ct);
            return result.ToCreatedHttpResult(dto => $"/api/v1/finance/journals/{dto.Id}");
        })
        .WithName("CreateJournalEntry")
        .WithSummary("Create a draft or posted journal entry")
        .RequirePermission(FinancePermissions.JournalsWrite);

        group.MapPost("/journals/{id:guid}/post", async (
            Guid id,
            ISender sender,
            CancellationToken ct) =>
        {
            var result = await sender.Send(new PostJournalEntryCommand(id), ct);
            return result.ToHttpResult();
        })
        .WithName("PostJournalEntry")
        .WithSummary("Post a draft journal entry")
        .RequirePermission(FinancePermissions.JournalsPost);

        // Reports
        group.MapGet("/reports/trial-balance", async (
            DateOnly? asOfDate,
            ISender sender,
            CancellationToken ct) =>
        {
            var result = await sender.Send(new GetTrialBalanceQuery(asOfDate), ct);
            return result.ToHttpResult();
        })
        .WithName("GetTrialBalance")
        .WithSummary("Calculate the Trial Balance")
        .RequirePermission(FinancePermissions.ReportsRead);

        group.MapGet("/reports/income-statement", async (
            DateOnly? fromDate,
            DateOnly? toDate,
            ISender sender,
            CancellationToken ct) =>
            (await sender.Send(new GetIncomeStatementQuery(fromDate, toDate), ct)).ToHttpResult())
        .WithName("GetIncomeStatement")
        .WithSummary("Calculate the Profit & Loss (Income Statement)")
        .RequirePermission(FinancePermissions.ReportsRead);

        group.MapGet("/reports/balance-sheet", async (
            DateOnly? asOfDate,
            ISender sender,
            CancellationToken ct) =>
            (await sender.Send(new GetBalanceSheetQuery(asOfDate), ct)).ToHttpResult())
        .WithName("GetBalanceSheet")
        .WithSummary("Calculate the Balance Sheet")
        .RequirePermission(FinancePermissions.ReportsRead);

        // Invoices & Payments (AP / AR)
        group.MapGet("/invoices", async (
            InvoiceType? type,
            ISender sender,
            CancellationToken ct) =>
            (await sender.Send(new GetInvoicesQuery(type), ct)).ToHttpResult())
        .WithName("GetInvoices")
        .WithSummary("List AP and AR invoices")
        .RequirePermission(FinancePermissions.InvoicesRead);

        group.MapPost("/invoices", async (
            CreateInvoiceCommand command,
            ISender sender,
            CancellationToken ct) =>
        {
            var result = await sender.Send(command, ct);
            return result.ToCreatedHttpResult(dto => $"/api/v1/finance/invoices/{dto.Id}");
        })
        .WithName("CreateInvoice")
        .WithSummary("Create an AP or AR invoice")
        .RequirePermission(FinancePermissions.InvoicesWrite);

        group.MapPost("/invoices/{id:guid}/issue", async (
            Guid id,
            ISender sender,
            CancellationToken ct) =>
            (await sender.Send(new IssueInvoiceCommand(id), ct)).ToHttpResult())
        .WithName("IssueInvoice")
        .WithSummary("Issue a draft invoice")
        .RequirePermission(FinancePermissions.InvoicesWrite);

        group.MapPost("/invoices/{id:guid}/payments", async (
            Guid id,
            RecordPaymentRequest body,
            ISender sender,
            CancellationToken ct) =>
        {
            var result = await sender.Send(new RecordPaymentCommand(id, body.Amount, body.Method, body.Reference), ct);
            return result.ToCreatedHttpResult(dto => $"/api/v1/finance/payments/{dto.Id}");
        })
        .WithName("RecordInvoicePayment")
        .WithSummary("Record a payment against an invoice")
        .RequirePermission(FinancePermissions.PaymentsWrite);

        // Bank Reconciliation
        group.MapGet("/reconciliation", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetBankReconciliationBoardQuery(), ct)).ToHttpResult())
        .WithName("GetBankReconciliationBoard")
        .WithSummary("Get bank statement lines and unreconciled payments")
        .RequirePermission(FinancePermissions.PaymentsWrite);

        group.MapPost("/reconciliation/lines", async (
            AddBankStatementLineCommand command,
            ISender sender,
            CancellationToken ct) =>
        {
            var result = await sender.Send(command, ct);
            return result.ToCreatedHttpResult(dto => $"/api/v1/finance/reconciliation/lines/{dto.Id}");
        })
        .WithName("AddBankStatementLine")
        .WithSummary("Import or add a bank statement line")
        .RequirePermission(FinancePermissions.PaymentsWrite);

        group.MapPost("/reconciliation/import", async (
            ImportBankStatementCommand command,
            ISender sender,
            CancellationToken ct) =>
            (await sender.Send(command, ct)).ToHttpResult())
        .WithName("ImportBankStatement")
        .WithSummary("Import and deduplicate bank statement rows")
        .RequirePermission(FinancePermissions.PaymentsWrite);

        group.MapPost("/payments/reconcile", async (
            ReconcilePaymentCommand command,
            ISender sender,
            CancellationToken ct) =>
            (await sender.Send(command, ct)).ToHttpResult())
        .WithName("ReconcilePayment")
        .WithSummary("Match a bank statement line to a payment")
        .RequirePermission(FinancePermissions.PaymentsWrite);

        // Tax Codes
        group.MapGet("/tax-codes", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetTaxCodesQuery(), ct)).ToHttpResult())
        .WithName("GetTaxCodes")
        .RequirePermission(FinancePermissions.AccountsRead);

        group.MapPost("/tax-codes", async (CreateTaxCodeCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/finance/tax-codes/{dto.Id}"))
        .WithName("CreateTaxCode")
        .RequirePermission(FinancePermissions.AccountsWrite);

        group.MapGet("/tax-codes/{code}/calculate", async (string code, decimal netAmount, ISender sender, CancellationToken ct) =>
            (await sender.Send(new CalculateTaxQuery(code, netAmount), ct)).ToHttpResult())
        .WithName("CalculateTax")
        .RequirePermission(FinancePermissions.AccountsRead);

        // Budgets vs Actuals
        group.MapGet("/budgets/variance", async (int fiscalYear, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetBudgetVarianceQuery(fiscalYear), ct)).ToHttpResult())
        .WithName("GetBudgetVariance")
        .RequirePermission(FinancePermissions.ReportsRead);

        group.MapPost("/budgets", async (UpsertBudgetLineCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToHttpResult())
        .WithName("UpsertBudgetLine")
        .RequirePermission(FinancePermissions.AccountsWrite);

        // Multi-Currency FX Rates
        group.MapGet("/fx-rates", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetExchangeRatesQuery(), ct)).ToHttpResult())
        .WithName("GetExchangeRates")
        .RequirePermission(FinancePermissions.AccountsRead);

        group.MapPost("/fx-rates", async (RecordExchangeRateCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/finance/fx-rates/{dto.Id}"))
        .WithName("RecordExchangeRate")
        .RequirePermission(FinancePermissions.AccountsWrite);

        group.MapGet("/fx-rates/convert", async (string from, string to, decimal amount, DateOnly? asOfDate, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ConvertCurrencyQuery(from, to, amount, asOfDate), ct)).ToHttpResult())
        .WithName("ConvertCurrency")
        .RequirePermission(FinancePermissions.AccountsRead);
    }
}

public sealed record RecordPaymentRequest(decimal Amount, PaymentMethod Method, string? Reference = null);
