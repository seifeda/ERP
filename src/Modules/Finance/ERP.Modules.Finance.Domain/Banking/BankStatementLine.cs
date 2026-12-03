using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Finance.Domain.Banking;

public sealed class BankStatementLine : AggregateRoot, IAuditable
{
    private BankStatementLine()
    {
    }

    public string BankAccountCode { get; private set; } = string.Empty;
    public DateOnly StatementDate { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public string? Reference { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = "USD";
    public bool IsReconciled { get; private set; }
    public Guid? MatchedPaymentId { get; private set; }
    public DateTimeOffset? ReconciledAt { get; private set; }

    public static Result<BankStatementLine> Create(
        Guid tenantId,
        string bankAccountCode,
        DateOnly statementDate,
        string description,
        decimal amount,
        string currency = "USD",
        string? reference = null)
    {
        if (string.IsNullOrWhiteSpace(bankAccountCode))
        {
            return Error.Validation("finance.bank.account_required", "Bank account code is required.");
        }

        if (string.IsNullOrWhiteSpace(description))
        {
            return Error.Validation("finance.bank.description_required", "Statement line description is required.");
        }

        if (amount == 0m)
        {
            return Error.Validation("finance.bank.amount_zero", "Statement line amount cannot be zero.");
        }

        var line = new BankStatementLine
        {
            BankAccountCode = bankAccountCode.Trim().ToUpperInvariant(),
            StatementDate = statementDate,
            Description = description.Trim(),
            Reference = reference?.Trim(),
            Amount = decimal.Round(amount, 4, MidpointRounding.AwayFromZero),
            Currency = currency.Trim().ToUpperInvariant(),
            IsReconciled = false
        };
        line.AssignTenant(tenantId);

        return line;
    }

    public Result ReconcileWith(Guid paymentId, DateTimeOffset reconciledAt)
    {
        if (IsReconciled)
        {
            return Error.Conflict("finance.bank.already_reconciled", "This statement line is already reconciled.");
        }

        if (paymentId == Guid.Empty)
        {
            return Error.Validation("finance.bank.payment_required", "A payment is required to reconcile.");
        }

        IsReconciled = true;
        MatchedPaymentId = paymentId;
        ReconciledAt = reconciledAt;
        return Result.Success();
    }
}
