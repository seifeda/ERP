using ERP.Modules.Finance.Domain.Accounts;
using ERP.Modules.Finance.Domain.Periods;
using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Finance.Domain.Journals;

public enum JournalStatus
{
    Draft = 0,
    Posted = 1,
    Reversed = 2
}

public sealed class JournalLine : Entity
{
    private JournalLine()
    {
    }

    internal JournalLine(
        Guid journalEntryId,
        Guid accountId,
        decimal debit,
        decimal credit,
        string? description,
        string? costCenterCode)
    {
        JournalEntryId = journalEntryId;
        AccountId = accountId;
        Debit = decimal.Round(debit, 4, MidpointRounding.AwayFromZero);
        Credit = decimal.Round(credit, 4, MidpointRounding.AwayFromZero);
        Description = description?.Trim();
        CostCenterCode = costCenterCode?.Trim();
    }

    public Guid JournalEntryId { get; private set; }
    public Guid AccountId { get; private set; }
    public decimal Debit { get; private set; }
    public decimal Credit { get; private set; }
    public string? Description { get; private set; }
    public string? CostCenterCode { get; private set; }
}

public sealed class JournalEntry : AggregateRoot, IAuditable
{
    private readonly List<JournalLine> _lines = [];

    private JournalEntry()
    {
    }

    public string EntryNumber { get; private set; } = string.Empty;
    public DateOnly EntryDate { get; private set; }
    public string Reference { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public string Currency { get; private set; } = "USD";
    public JournalStatus Status { get; private set; } = JournalStatus.Draft;
    public DateTimeOffset? PostedAt { get; private set; }
    public string? PostedBy { get; private set; }
    public Guid? ReversedEntryId { get; private set; }

    public IReadOnlyCollection<JournalLine> Lines => _lines.AsReadOnly();
    public decimal TotalDebit => _lines.Sum(l => l.Debit);
    public decimal TotalCredit => _lines.Sum(l => l.Credit);
    public bool IsBalanced => TotalDebit > 0m && TotalDebit == TotalCredit;

    public static Result<JournalEntry> CreateDraft(
        Guid tenantId,
        string entryNumber,
        DateOnly entryDate,
        string reference,
        string? description,
        string currency = "USD")
    {
        if (string.IsNullOrWhiteSpace(entryNumber))
        {
            return Error.Validation("finance.journal.number_required", "Journal entry number is required.");
        }

        if (string.IsNullOrWhiteSpace(reference))
        {
            return Error.Validation("finance.journal.reference_required", "Reference is required.");
        }

        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
        {
            return Error.Validation("finance.journal.currency_invalid", "Currency must be a 3-letter ISO code.");
        }

        var entry = new JournalEntry
        {
            EntryNumber = entryNumber.Trim().ToUpperInvariant(),
            EntryDate = entryDate,
            Reference = reference.Trim(),
            Description = description?.Trim(),
            Currency = currency.Trim().ToUpperInvariant(),
            Status = JournalStatus.Draft
        };
        entry.AssignTenant(tenantId);

        return entry;
    }

    public Result AddLine(
        Guid accountId,
        decimal debit,
        decimal credit,
        string? description = null,
        string? costCenterCode = null)
    {
        if (Status != JournalStatus.Draft)
        {
            return Error.Conflict("finance.journal.immutable", "Only draft journal entries can be modified.");
        }

        if (accountId == Guid.Empty)
        {
            return Error.Validation("finance.journal.account_required", "Account is required on each journal line.");
        }

        if (debit < 0m || credit < 0m)
        {
            return Error.Validation("finance.journal.negative_amount", "Debit and credit amounts must be non-negative.");
        }

        if (debit > 0m && credit > 0m)
        {
            return Error.Validation("finance.journal.both_sides", "A journal line cannot have both a debit and a credit.");
        }

        if (debit == 0m && credit == 0m)
        {
            return Error.Validation("finance.journal.zero_line", "A journal line must have either a debit or a credit.");
        }

        _lines.Add(new JournalLine(Id, accountId, debit, credit, description, costCenterCode));
        return Result.Success();
    }

    public Result Post(
        FiscalPeriod? period,
        IReadOnlyDictionary<Guid, Account> accounts,
        DateTimeOffset postedAt,
        string actor)
    {
        if (Status != JournalStatus.Draft)
        {
            return Error.Conflict("finance.journal.already_posted", $"Journal entry {EntryNumber} is already {Status}.");
        }

        if (_lines.Count < 2)
        {
            return Error.Validation("finance.journal.min_lines", "A journal entry requires at least two lines.");
        }

        if (!IsBalanced)
        {
            return Error.Validation(
                "finance.journal.unbalanced",
                $"Entry is out of balance: debits ({TotalDebit:N2}) do not equal credits ({TotalCredit:N2}).");
        }

        if (period is null)
        {
            return Error.Validation(
                "finance.journal.period_missing",
                $"No fiscal period exists for {EntryDate:yyyy-MM}. Open the period before posting.");
        }

        if (period.IsClosed)
        {
            return Error.Conflict(
                "finance.journal.period_closed",
                $"Entry date {EntryDate:yyyy-MM-dd} falls in a closed period ({period.DisplayName}). Choose an open period or reopen it.");
        }

        if (period.Year != EntryDate.Year || period.Month != EntryDate.Month)
        {
            return Error.Validation(
                "finance.journal.period_mismatch",
                $"Entry date {EntryDate:yyyy-MM-dd} does not match fiscal period {period.DisplayName}.");
        }

        foreach (var line in _lines)
        {
            if (!accounts.TryGetValue(line.AccountId, out var account))
            {
                return Error.NotFound("finance.account.not_found", $"Account {line.AccountId} was not found.");
            }

            if (!account.IsActive)
            {
                return Error.Validation("finance.account.inactive", $"Account {account.Code} ({account.Name}) is inactive.");
            }

            if (!account.IsPostable)
            {
                return Error.Validation("finance.account.not_postable", $"Account {account.Code} ({account.Name}) is a summary account and cannot be posted to directly.");
            }
        }

        Status = JournalStatus.Posted;
        PostedAt = postedAt;
        PostedBy = actor;
        return Result.Success();
    }

    public Result<JournalEntry> Reverse(
        string reversalNumber,
        DateOnly reversalDate,
        FiscalPeriod? period,
        IReadOnlyDictionary<Guid, Account> accounts,
        DateTimeOffset now,
        string actor)
    {
        if (Status != JournalStatus.Posted)
        {
            return Error.Conflict("finance.journal.not_posted", "Only posted journal entries can be reversed.");
        }

        var draftResult = CreateDraft(
            TenantId,
            reversalNumber,
            reversalDate,
            $"REV-{EntryNumber}",
            $"Reversal of {EntryNumber}: {Description}",
            Currency);

        if (draftResult.IsFailure)
        {
            return draftResult;
        }

        var reversal = draftResult.Value;
        reversal.ReversedEntryId = Id;

        foreach (var line in _lines)
        {
            var addResult = reversal.AddLine(line.AccountId, line.Credit, line.Debit, line.Description, line.CostCenterCode);
            if (addResult.IsFailure)
            {
                return addResult.Error;
            }
        }

        var postResult = reversal.Post(period, accounts, now, actor);
        if (postResult.IsFailure)
        {
            return postResult.Error;
        }

        Status = JournalStatus.Reversed;
        return reversal;
    }
}
