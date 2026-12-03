using ERP.Modules.Finance.Application.Abstractions;
using ERP.Modules.Finance.Domain.Accounts;
using ERP.Modules.Finance.Domain.Journals;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Finance.Application.Reports;

public sealed record TrialBalanceRowDto(
    Guid AccountId,
    string AccountCode,
    string AccountName,
    AccountType AccountType,
    decimal TotalDebit,
    decimal TotalCredit,
    decimal NetBalance);

public sealed record TrialBalanceReportDto(
    DateOnly? AsOfDate,
    decimal TotalDebits,
    decimal TotalCredits,
    IReadOnlyList<TrialBalanceRowDto> Rows);

public sealed record GetTrialBalanceQuery(DateOnly? AsOfDate = null) : IQuery<TrialBalanceReportDto>;

public sealed class GetTrialBalanceHandler(IFinanceDbContext db)
    : IRequestHandler<GetTrialBalanceQuery, Result<TrialBalanceReportDto>>
{
    public async Task<Result<TrialBalanceReportDto>> Handle(GetTrialBalanceQuery request, CancellationToken ct)
    {
        var accounts = await db.Accounts
            .AsNoTracking()
            .Where(a => a.IsPostable)
            .OrderBy(a => a.Code)
            .ToListAsync(ct);

        var entriesQuery = db.JournalEntries
            .AsNoTracking()
            .Where(j => j.Status == JournalStatus.Posted);

        if (request.AsOfDate is { } asOf)
        {
            entriesQuery = entriesQuery.Where(j => j.EntryDate <= asOf);
        }

        var postedLines = await entriesQuery
            .SelectMany(j => j.Lines)
            .GroupBy(l => l.AccountId)
            .Select(g => new
            {
                AccountId = g.Key,
                Debit = g.Sum(x => x.Debit),
                Credit = g.Sum(x => x.Credit)
            })
            .ToDictionaryAsync(x => x.AccountId, ct);

        var rows = new List<TrialBalanceRowDto>(accounts.Count);
        foreach (var account in accounts)
        {
            postedLines.TryGetValue(account.Id, out var sums);
            var debit = sums?.Debit ?? 0m;
            var credit = sums?.Credit ?? 0m;
            rows.Add(new TrialBalanceRowDto(
                account.Id,
                account.Code,
                account.Name,
                account.Type,
                debit,
                credit,
                debit - credit));
        }

        return new TrialBalanceReportDto(
            request.AsOfDate,
            rows.Sum(r => r.TotalDebit),
            rows.Sum(r => r.TotalCredit),
            rows);
    }
}
