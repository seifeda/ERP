using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Finance.Domain.Controls;

public enum TaxScope
{
    Sales = 1,
    Purchase = 2,
    Both = 3
}

public sealed class TaxCode : AggregateRoot, IAuditable
{
    private TaxCode() { }

    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public decimal RatePercent { get; private set; }
    public TaxScope Scope { get; private set; } = TaxScope.Both;
    public bool IsActive { get; private set; } = true;

    public static Result<TaxCode> Create(Guid tenantId, string code, string name, decimal ratePercent, TaxScope scope)
    {
        if (string.IsNullOrWhiteSpace(code))
            return Error.Validation("finance.tax.code_required", "Tax code is required.");
        if (string.IsNullOrWhiteSpace(name))
            return Error.Validation("finance.tax.name_required", "Tax name is required.");
        if (ratePercent < 0m || ratePercent > 100m)
            return Error.Validation("finance.tax.rate_invalid", "Tax rate must be between 0% and 100%.");

        var entity = new TaxCode
        {
            Code = code.Trim().ToUpperInvariant(),
            Name = name.Trim(),
            RatePercent = decimal.Round(ratePercent, 4, MidpointRounding.AwayFromZero),
            Scope = scope,
            IsActive = true
        };
        entity.AssignTenant(tenantId);
        return entity;
    }

    public decimal CalculateTax(decimal netAmount) =>
        decimal.Round(netAmount * (RatePercent / 100m), 2, MidpointRounding.AwayFromZero);
}

public sealed class BudgetLine : AggregateRoot, IAuditable
{
    private BudgetLine() { }

    public int FiscalYear { get; private set; }
    public Guid AccountId { get; private set; }
    public string CostCenterCode { get; private set; } = "GENERAL";
    public decimal BudgetAmount { get; private set; }
    public string? Notes { get; private set; }

    public static Result<BudgetLine> Create(
        Guid tenantId,
        int fiscalYear,
        Guid accountId,
        decimal budgetAmount,
        string? costCenterCode = null,
        string? notes = null)
    {
        if (fiscalYear < 2000 || fiscalYear > 2100)
            return Error.Validation("finance.budget.year_invalid", "Fiscal year must be between 2000 and 2100.");
        if (accountId == Guid.Empty)
            return Error.Validation("finance.budget.account_required", "GL account is required.");
        if (budgetAmount < 0m)
            return Error.Validation("finance.budget.amount_invalid", "Budget amount cannot be negative.");

        var entity = new BudgetLine
        {
            FiscalYear = fiscalYear,
            AccountId = accountId,
            CostCenterCode = string.IsNullOrWhiteSpace(costCenterCode) ? "GENERAL" : costCenterCode.Trim().ToUpperInvariant(),
            BudgetAmount = decimal.Round(budgetAmount, 2, MidpointRounding.AwayFromZero),
            Notes = notes?.Trim()
        };
        entity.AssignTenant(tenantId);
        return entity;
    }

    public Result UpdateAmount(decimal budgetAmount, string? notes = null)
    {
        if (budgetAmount < 0m)
            return Error.Validation("finance.budget.amount_invalid", "Budget amount cannot be negative.");
        BudgetAmount = decimal.Round(budgetAmount, 2, MidpointRounding.AwayFromZero);
        Notes = notes?.Trim();
        return Result.Success();
    }
}

public sealed class ExchangeRate : AggregateRoot, IAuditable
{
    private ExchangeRate() { }

    public string FromCurrency { get; private set; } = "USD";
    public string ToCurrency { get; private set; } = "ETB";
    public DateOnly EffectiveDate { get; private set; }
    public decimal Rate { get; private set; }

    public static Result<ExchangeRate> Create(
        Guid tenantId,
        string fromCurrency,
        string toCurrency,
        DateOnly effectiveDate,
        decimal rate)
    {
        if (string.IsNullOrWhiteSpace(fromCurrency) || fromCurrency.Trim().Length != 3)
            return Error.Validation("finance.fx.from_invalid", "Source currency must be a 3-letter ISO code.");
        if (string.IsNullOrWhiteSpace(toCurrency) || toCurrency.Trim().Length != 3)
            return Error.Validation("finance.fx.to_invalid", "Target currency must be a 3-letter ISO code.");
        if (rate <= 0m)
            return Error.Validation("finance.fx.rate_invalid", "Exchange rate must be positive.");

        var from = fromCurrency.Trim().ToUpperInvariant();
        var to = toCurrency.Trim().ToUpperInvariant();
        if (from == to)
            return Error.Validation("finance.fx.same_currency", "Source and target currencies must differ.");

        var entity = new ExchangeRate
        {
            FromCurrency = from,
            ToCurrency = to,
            EffectiveDate = effectiveDate,
            Rate = decimal.Round(rate, 6, MidpointRounding.AwayFromZero)
        };
        entity.AssignTenant(tenantId);
        return entity;
    }
}
