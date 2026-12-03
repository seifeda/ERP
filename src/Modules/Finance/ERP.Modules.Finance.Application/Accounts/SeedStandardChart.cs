using ERP.Modules.Finance.Application.Abstractions;
using ERP.Modules.Finance.Domain.Accounts;
using ERP.Modules.Finance.Domain.Periods;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Finance.Application.Accounts;

public sealed record SeedStandardChartCommand(string Currency = "USD") : ICommand<int>;

public sealed class SeedStandardChartHandler(
    IFinanceDbContext db,
    ITenantContext tenantContext,
    IDateTimeProvider clock,
    ICacheService cache) : IRequestHandler<SeedStandardChartCommand, Result<int>>
{
    public async Task<Result<int>> Handle(SeedStandardChartCommand request, CancellationToken ct)
    {
        if (await db.Accounts.AnyAsync(ct))
        {
            return 0;
        }

        var currency = string.IsNullOrWhiteSpace(request.Currency) ? "USD" : request.Currency.Trim().ToUpperInvariant();
        var seeds = new (string Code, string Name, AccountType Type, bool Postable)[]
        {
            ("1000", "Assets", AccountType.Asset, false),
            ("1010", "Cash & Bank Operating", AccountType.Asset, true),
            ("1200", "Accounts Receivable", AccountType.Asset, true),
            ("1300", "Inventory Asset", AccountType.Asset, true),
            ("2000", "Liabilities", AccountType.Liability, false),
            ("2010", "Accounts Payable", AccountType.Liability, true),
            ("2200", "Accrued Payroll & Taxes", AccountType.Liability, true),
            ("3000", "Equity", AccountType.Equity, false),
            ("3100", "Retained Earnings", AccountType.Equity, true),
            ("4000", "Revenue", AccountType.Revenue, false),
            ("4010", "Product & Service Sales", AccountType.Revenue, true),
            ("5000", "Expenses", AccountType.Expense, false),
            ("5010", "Cost of Goods Sold", AccountType.Expense, true),
            ("5100", "Payroll & Benefits Expense", AccountType.Expense, true),
            ("5200", "Operating & General Expense", AccountType.Expense, true)
        };

        foreach (var (code, name, type, postable) in seeds)
        {
            var created = Account.Create(tenantContext.TenantId, code, name, type, currency, isPostable: postable);
            if (created.IsSuccess)
            {
                db.Accounts.Add(created.Value);
            }
        }

        var today = clock.TodayUtc;
        var hasPeriod = await db.FiscalPeriods.AnyAsync(p => p.Year == today.Year && p.Month == today.Month, ct);
        if (!hasPeriod)
        {
            var period = FiscalPeriod.Create(tenantContext.TenantId, today.Year, today.Month);
            if (period.IsSuccess)
            {
                db.FiscalPeriods.Add(period.Value);
            }
        }

        await db.SaveChangesAsync(ct);
        await cache.RemoveAsync($"finance:{tenantContext.TenantId}:coa", ct);
        return seeds.Length;
    }
}
