using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Finance.Domain.Accounts;

public enum AccountType
{
    Asset = 1,
    Liability = 2,
    Equity = 3,
    Revenue = 4,
    Expense = 5
}

public sealed class Account : AggregateRoot, IAuditable
{
    private Account()
    {
    }

    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public AccountType Type { get; private set; }
    public string Currency { get; private set; } = "USD";
    public Guid? ParentAccountId { get; private set; }
    public bool IsPostable { get; private set; } = true;
    public bool IsActive { get; private set; } = true;

    public static Result<Account> Create(
        Guid tenantId,
        string code,
        string name,
        AccountType type,
        string currency = "USD",
        Guid? parentAccountId = null,
        bool isPostable = true)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return Error.Validation("finance.account.code_required", "Account code is required.");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return Error.Validation("finance.account.name_required", "Account name is required.");
        }

        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
        {
            return Error.Validation("finance.account.currency_invalid", "Currency must be a 3-letter ISO code.");
        }

        var account = new Account
        {
            Code = code.Trim().ToUpperInvariant(),
            Name = name.Trim(),
            Type = type,
            Currency = currency.Trim().ToUpperInvariant(),
            ParentAccountId = parentAccountId,
            IsPostable = isPostable,
            IsActive = true
        };
        account.AssignTenant(tenantId);

        return account;
    }

    public Result Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return Error.Validation("finance.account.name_required", "Account name is required.");
        }

        Name = name.Trim();
        return Result.Success();
    }

    public void Deactivate() => IsActive = false;
    public void Activate() => IsActive = true;
}
