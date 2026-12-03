using ERP.BuildingBlocks.Web;
using ERP.Modules.Finance.Application.Accounts;
using ERP.Modules.Finance.Application.Journals;
using ERP.Modules.Finance.Application.Periods;
using ERP.Modules.Finance.Application.Reports;
using ERP.Modules.Finance.Contracts;
using ERP.Modules.Finance.Domain.Accounts;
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
            bool activeOnly,
            ISender sender,
            CancellationToken ct) =>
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
    }
}
