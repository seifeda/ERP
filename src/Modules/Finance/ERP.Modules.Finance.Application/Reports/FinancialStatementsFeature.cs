using ERP.Modules.Finance.Application.Abstractions;
using ERP.Modules.Finance.Domain.Accounts;
using ERP.Modules.Finance.Domain.Journals;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Finance.Application.Reports;

public sealed record StatementLineDto(string AccountCode, string AccountName, decimal Amount);

public sealed record IncomeStatementDto(
    DateOnly? FromDate,
    DateOnly? ToDate,
    IReadOnlyList<StatementLineDto> RevenueLines,
    IReadOnlyList<StatementLineDto> ExpenseLines,
    decimal TotalRevenue,
    decimal TotalExpenses,
    decimal NetIncome);

public sealed record BalanceSheetDto(
    DateOnly? AsOfDate,
    IReadOnlyList<StatementLineDto> AssetLines,
    IReadOnlyList<StatementLineDto> LiabilityLines,
    IReadOnlyList<StatementLineDto> EquityLines,
    decimal TotalAssets,
    decimal TotalLiabilities,
    decimal TotalEquity,
    decimal RetainedNetIncome);

public sealed record GetIncomeStatementQuery(DateOnly? FromDate = null, DateOnly? ToDate = null)
    : IQuery<IncomeStatementDto>;

public sealed class GetIncomeStatementHandler(IFinanceDbContext db)
    : IRequestHandler<GetIncomeStatementQuery, Result<IncomeStatementDto>>
{
    public async Task<Result<IncomeStatementDto>> Handle(GetIncomeStatementQuery request, CancellationToken ct)
    {
        var accounts = await db.Accounts
            .AsNoTracking()
            .Where(a => a.IsPostable && (a.Type == AccountType.Revenue || a.Type == AccountType.Expense))
            .OrderBy(a => a.Code)
            .ToListAsync(ct);

        var entries = db.JournalEntries.AsNoTracking().Where(j => j.Status == JournalStatus.Posted);
        if (request.FromDate is { } from) entries = entries.Where(j => j.EntryDate >= from);
        if (request.ToDate is { } to) entries = entries.Where(j => j.EntryDate <= to);

        var sums = await entries
            .SelectMany(j => j.Lines)
            .GroupBy(l => l.AccountId)
            .Select(g => new { AccountId = g.Key, Debit = g.Sum(x => x.Debit), Credit = g.Sum(x => x.Credit) })
            .ToDictionaryAsync(x => x.AccountId, ct);

        var rev = new List<StatementLineDto>();
        var exp = new List<StatementLineDto>();

        foreach (var acc in accounts)
        {
            sums.TryGetValue(acc.Id, out var s);
            var debit = s?.Debit ?? 0m;
            var credit = s?.Credit ?? 0m;

            if (acc.Type == AccountType.Revenue)
            {
                rev.Add(new StatementLineDto(acc.Code, acc.Name, credit - debit));
            }
            else
            {
                exp.Add(new StatementLineDto(acc.Code, acc.Name, debit - credit));
            }
        }

        var totalRev = rev.Sum(x => x.Amount);
        var totalExp = exp.Sum(x => x.Amount);
        return new IncomeStatementDto(request.FromDate, request.ToDate, rev, exp, totalRev, totalExp, totalRev - totalExp);
    }
}

public sealed record GetBalanceSheetQuery(DateOnly? AsOfDate = null) : IQuery<BalanceSheetDto>;

public sealed class GetBalanceSheetHandler(IFinanceDbContext db)
    : IRequestHandler<GetBalanceSheetQuery, Result<BalanceSheetDto>>
{
    public async Task<Result<BalanceSheetDto>> Handle(GetBalanceSheetQuery request, CancellationToken ct)
    {
        var accounts = await db.Accounts.AsNoTracking().Where(a => a.IsPostable).OrderBy(a => a.Code).ToListAsync(ct);

        var entries = db.JournalEntries.AsNoTracking().Where(j => j.Status == JournalStatus.Posted);
        if (request.AsOfDate is { } asOf) entries = entries.Where(j => j.EntryDate <= asOf);

        var sums = await entries
            .SelectMany(j => j.Lines)
            .GroupBy(l => l.AccountId)
            .Select(g => new { AccountId = g.Key, Debit = g.Sum(x => x.Debit), Credit = g.Sum(x => x.Credit) })
            .ToDictionaryAsync(x => x.AccountId, ct);

        var assets = new List<StatementLineDto>();
        var liabilities = new List<StatementLineDto>();
        var equity = new List<StatementLineDto>();
        decimal netIncome = 0m;

        foreach (var acc in accounts)
        {
            sums.TryGetValue(acc.Id, out var s);
            var debit = s?.Debit ?? 0m;
            var credit = s?.Credit ?? 0m;

            switch (acc.Type)
            {
                case AccountType.Asset:
                    assets.Add(new StatementLineDto(acc.Code, acc.Name, debit - credit));
                    break;
                case AccountType.Liability:
                    liabilities.Add(new StatementLineDto(acc.Code, acc.Name, credit - debit));
                    break;
                case AccountType.Equity:
                    equity.Add(new StatementLineDto(acc.Code, acc.Name, credit - debit));
                    break;
                case AccountType.Revenue:
                    netIncome += credit - debit;
                    break;
                case AccountType.Expense:
                    netIncome -= debit - credit;
                    break;
            }
        }

        return new BalanceSheetDto(
            request.AsOfDate,
            assets,
            liabilities,
            equity,
            assets.Sum(x => x.Amount),
            liabilities.Sum(x => x.Amount),
            equity.Sum(x => x.Amount),
            netIncome);
    }
}
