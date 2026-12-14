using ERP.Modules.Finance.Application.Abstractions;
using ERP.Modules.Finance.Domain.Accounts;
using ERP.Modules.Finance.Domain.Controls;
using ERP.Modules.Finance.Domain.Journals;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Finance.Application.Controls;

public sealed record TaxCodeDto(Guid Id, string Code, string Name, decimal RatePercent, TaxScope Scope, bool IsActive);
public sealed record TaxCalculationDto(string TaxCode, decimal NetAmount, decimal RatePercent, decimal TaxAmount, decimal GrossAmount);
public sealed record BudgetVarianceDto(Guid Id, int FiscalYear, Guid AccountId, string AccountCode, string AccountName,
    AccountType AccountType, string CostCenterCode, decimal BudgetAmount, decimal ActualAmount, decimal Variance, decimal UtilizationPct);
public sealed record ExchangeRateDto(Guid Id, string FromCurrency, string ToCurrency, DateOnly EffectiveDate, decimal Rate);
public sealed record CurrencyConversionDto(string FromCurrency, string ToCurrency, decimal SourceAmount, decimal Rate, decimal ConvertedAmount, DateOnly EffectiveDate);

public sealed record CreateTaxCodeCommand(string Code, string Name, decimal RatePercent, TaxScope Scope = TaxScope.Both) : ICommand<TaxCodeDto>;

public sealed class CreateTaxCodeValidator : AbstractValidator<CreateTaxCodeCommand>
{
    public CreateTaxCodeValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(32);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.RatePercent).InclusiveBetween(0m, 100m);
    }
}

public sealed class CreateTaxCodeHandler(IFinanceDbContext db, ITenantContext tenantContext)
    : IRequestHandler<CreateTaxCodeCommand, Result<TaxCodeDto>>
{
    public async Task<Result<TaxCodeDto>> Handle(CreateTaxCodeCommand request, CancellationToken ct)
    {
        var code = request.Code.Trim().ToUpperInvariant();
        if (await db.TaxCodes.AnyAsync(x => x.Code == code, ct))
            return Error.Conflict("finance.tax.duplicate_code", $"Tax code '{code}' already exists.");

        var created = TaxCode.Create(tenantContext.TenantId, code, request.Name, request.RatePercent, request.Scope);
        if (created.IsFailure) return created.Error;

        db.TaxCodes.Add(created.Value);
        await db.SaveChangesAsync(ct);
        var t = created.Value;
        return new TaxCodeDto(t.Id, t.Code, t.Name, t.RatePercent, t.Scope, t.IsActive);
    }
}

public sealed record GetTaxCodesQuery : IQuery<IReadOnlyList<TaxCodeDto>>;
public sealed class GetTaxCodesHandler(IFinanceDbContext db)
    : IRequestHandler<GetTaxCodesQuery, Result<IReadOnlyList<TaxCodeDto>>>
{
    public async Task<Result<IReadOnlyList<TaxCodeDto>>> Handle(GetTaxCodesQuery request, CancellationToken ct) =>
        await db.TaxCodes.AsNoTracking().OrderBy(x => x.Code)
            .Select(x => new TaxCodeDto(x.Id, x.Code, x.Name, x.RatePercent, x.Scope, x.IsActive))
            .ToListAsync(ct);
}

public sealed record CalculateTaxQuery(string TaxCode, decimal NetAmount) : IQuery<TaxCalculationDto>;
public sealed class CalculateTaxHandler(IFinanceDbContext db)
    : IRequestHandler<CalculateTaxQuery, Result<TaxCalculationDto>>
{
    public async Task<Result<TaxCalculationDto>> Handle(CalculateTaxQuery request, CancellationToken ct)
    {
        var code = request.TaxCode.Trim().ToUpperInvariant();
        var tax = await db.TaxCodes.AsNoTracking().FirstOrDefaultAsync(x => x.Code == code && x.IsActive, ct);
        if (tax is null) return Error.NotFound("finance.tax.not_found", $"Active tax code '{code}' was not found.");

        var taxAmount = tax.CalculateTax(request.NetAmount);
        return new TaxCalculationDto(tax.Code, request.NetAmount, tax.RatePercent, taxAmount, request.NetAmount + taxAmount);
    }
}

public sealed record UpsertBudgetLineCommand(
    int FiscalYear,
    Guid AccountId,
    decimal BudgetAmount,
    string? CostCenterCode = null,
    string? Notes = null) : ICommand<BudgetVarianceDto>;

public sealed class UpsertBudgetLineValidator : AbstractValidator<UpsertBudgetLineCommand>
{
    public UpsertBudgetLineValidator()
    {
        RuleFor(x => x.FiscalYear).InclusiveBetween(2000, 2100);
        RuleFor(x => x.AccountId).NotEmpty();
        RuleFor(x => x.BudgetAmount).GreaterThanOrEqualTo(0m);
    }
}

public sealed class UpsertBudgetLineHandler(IFinanceDbContext db, ITenantContext tenantContext)
    : IRequestHandler<UpsertBudgetLineCommand, Result<BudgetVarianceDto>>
{
    public async Task<Result<BudgetVarianceDto>> Handle(UpsertBudgetLineCommand request, CancellationToken ct)
    {
        var account = await db.Accounts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.AccountId, ct);
        if (account is null) return Error.NotFound("finance.account.not_found", "GL account was not found.");

        var cc = string.IsNullOrWhiteSpace(request.CostCenterCode) ? "GENERAL" : request.CostCenterCode.Trim().ToUpperInvariant();
        var existing = await db.BudgetLines.FirstOrDefaultAsync(
            x => x.FiscalYear == request.FiscalYear && x.AccountId == request.AccountId && x.CostCenterCode == cc, ct);

        BudgetLine line;
        if (existing is not null)
        {
            var upd = existing.UpdateAmount(request.BudgetAmount, request.Notes);
            if (upd.IsFailure) return upd.Error;
            line = existing;
        }
        else
        {
            var created = BudgetLine.Create(tenantContext.TenantId, request.FiscalYear, request.AccountId, request.BudgetAmount, cc, request.Notes);
            if (created.IsFailure) return created.Error;
            line = created.Value;
            db.BudgetLines.Add(line);
        }

        await db.SaveChangesAsync(ct);

        var actual = await ComputeActualAsync(db, request.FiscalYear, account, ct);
        var variance = line.BudgetAmount - actual;
        var pct = line.BudgetAmount > 0m ? decimal.Round((actual / line.BudgetAmount) * 100m, 2) : 0m;
        return new BudgetVarianceDto(line.Id, line.FiscalYear, account.Id, account.Code, account.Name,
            account.Type, line.CostCenterCode, line.BudgetAmount, actual, variance, pct);
    }

    internal static async Task<decimal> ComputeActualAsync(IFinanceDbContext db, int fiscalYear, Account account, CancellationToken ct)
    {
        var start = new DateOnly(fiscalYear, 1, 1);
        var end = new DateOnly(fiscalYear, 12, 31);
        var postedEntryIds = await db.JournalEntries.AsNoTracking()
            .Where(j => j.Status == JournalStatus.Posted && j.EntryDate >= start && j.EntryDate <= end)
            .Select(j => j.Id)
            .ToListAsync(ct);

        if (postedEntryIds.Count == 0) return 0m;

        var lines = await db.JournalLines.AsNoTracking()
            .Where(l => postedEntryIds.Contains(l.JournalEntryId) && l.AccountId == account.Id)
            .ToListAsync(ct);

        var debit = lines.Sum(x => x.Debit);
        var credit = lines.Sum(x => x.Credit);
        return account.Type is AccountType.Revenue or AccountType.Liability or AccountType.Equity
            ? credit - debit
            : debit - credit;
    }
}

public sealed record GetBudgetVarianceQuery(int FiscalYear) : IQuery<IReadOnlyList<BudgetVarianceDto>>;
public sealed class GetBudgetVarianceHandler(IFinanceDbContext db)
    : IRequestHandler<GetBudgetVarianceQuery, Result<IReadOnlyList<BudgetVarianceDto>>>
{
    public async Task<Result<IReadOnlyList<BudgetVarianceDto>>> Handle(GetBudgetVarianceQuery request, CancellationToken ct)
    {
        var budgets = await db.BudgetLines.AsNoTracking()
            .Where(x => x.FiscalYear == request.FiscalYear)
            .OrderBy(x => x.CostCenterCode)
            .ToListAsync(ct);

        if (budgets.Count == 0) return Array.Empty<BudgetVarianceDto>();

        var accountIds = budgets.Select(x => x.AccountId).Distinct().ToArray();
        var accounts = await db.Accounts.AsNoTracking()
            .Where(a => accountIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, ct);

        var result = new List<BudgetVarianceDto>(budgets.Count);
        foreach (var b in budgets)
        {
            if (!accounts.TryGetValue(b.AccountId, out var account)) continue;
            var actual = await UpsertBudgetLineHandler.ComputeActualAsync(db, request.FiscalYear, account, ct);
            var variance = b.BudgetAmount - actual;
            var pct = b.BudgetAmount > 0m ? decimal.Round((actual / b.BudgetAmount) * 100m, 2) : 0m;
            result.Add(new BudgetVarianceDto(b.Id, b.FiscalYear, account.Id, account.Code, account.Name,
                account.Type, b.CostCenterCode, b.BudgetAmount, actual, variance, pct));
        }

        return result.OrderBy(x => x.AccountCode).ToList();
    }
}

public sealed record RecordExchangeRateCommand(
    string FromCurrency,
    string ToCurrency,
    DateOnly EffectiveDate,
    decimal Rate) : ICommand<ExchangeRateDto>;

public sealed class RecordExchangeRateValidator : AbstractValidator<RecordExchangeRateCommand>
{
    public RecordExchangeRateValidator()
    {
        RuleFor(x => x.FromCurrency).NotEmpty().Length(3);
        RuleFor(x => x.ToCurrency).NotEmpty().Length(3);
        RuleFor(x => x.Rate).GreaterThan(0m);
    }
}

public sealed class RecordExchangeRateHandler(IFinanceDbContext db, ITenantContext tenantContext)
    : IRequestHandler<RecordExchangeRateCommand, Result<ExchangeRateDto>>
{
    public async Task<Result<ExchangeRateDto>> Handle(RecordExchangeRateCommand request, CancellationToken ct)
    {
        var created = ExchangeRate.Create(tenantContext.TenantId, request.FromCurrency, request.ToCurrency, request.EffectiveDate, request.Rate);
        if (created.IsFailure) return created.Error;

        db.ExchangeRates.Add(created.Value);
        await db.SaveChangesAsync(ct);
        var fx = created.Value;
        return new ExchangeRateDto(fx.Id, fx.FromCurrency, fx.ToCurrency, fx.EffectiveDate, fx.Rate);
    }
}

public sealed record GetExchangeRatesQuery : IQuery<IReadOnlyList<ExchangeRateDto>>;
public sealed class GetExchangeRatesHandler(IFinanceDbContext db)
    : IRequestHandler<GetExchangeRatesQuery, Result<IReadOnlyList<ExchangeRateDto>>>
{
    public async Task<Result<IReadOnlyList<ExchangeRateDto>>> Handle(GetExchangeRatesQuery request, CancellationToken ct) =>
        await db.ExchangeRates.AsNoTracking()
            .OrderByDescending(x => x.EffectiveDate)
            .ThenBy(x => x.FromCurrency)
            .Take(100)
            .Select(x => new ExchangeRateDto(x.Id, x.FromCurrency, x.ToCurrency, x.EffectiveDate, x.Rate))
            .ToListAsync(ct);
}

public sealed record ConvertCurrencyQuery(string FromCurrency, string ToCurrency, decimal Amount, DateOnly? AsOfDate = null)
    : IQuery<CurrencyConversionDto>;

public sealed class ConvertCurrencyHandler(IFinanceDbContext db, IDateTimeProvider clock)
    : IRequestHandler<ConvertCurrencyQuery, Result<CurrencyConversionDto>>
{
    public async Task<Result<CurrencyConversionDto>> Handle(ConvertCurrencyQuery request, CancellationToken ct)
    {
        var from = request.FromCurrency.Trim().ToUpperInvariant();
        var to = request.ToCurrency.Trim().ToUpperInvariant();
        var date = request.AsOfDate ?? clock.TodayUtc;

        if (from == to)
            return new CurrencyConversionDto(from, to, request.Amount, 1m, request.Amount, date);

        var rate = await db.ExchangeRates.AsNoTracking()
            .Where(x => x.FromCurrency == from && x.ToCurrency == to && x.EffectiveDate <= date)
            .OrderByDescending(x => x.EffectiveDate)
            .FirstOrDefaultAsync(ct);

        if (rate is null)
            return Error.NotFound("finance.fx.not_found", $"No exchange rate found for {from}->{to} on or before {date:yyyy-MM-dd}.");

        var converted = decimal.Round(request.Amount * rate.Rate, 2, MidpointRounding.AwayFromZero);
        return new CurrencyConversionDto(from, to, request.Amount, rate.Rate, converted, rate.EffectiveDate);
    }
}
