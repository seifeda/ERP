using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Finance.Domain.Periods;

public sealed class PeriodCloseChecklistItem : AggregateRoot, IAuditable
{
    private PeriodCloseChecklistItem() { }

    public Guid FiscalPeriodId { get; private set; }
    public int SortOrder { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public bool IsComplete { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public string? CompletedBy { get; private set; }

    public static IReadOnlyList<PeriodCloseChecklistItem> CreateDefaults(Guid tenantId, Guid periodId) =>
    [
        Create(tenantId, periodId, 1, "Review and post all journal entries"),
        Create(tenantId, periodId, 2, "Reconcile bank statement transactions"),
        Create(tenantId, periodId, 3, "Review accounts receivable and payable balances"),
        Create(tenantId, periodId, 4, "Review the trial balance and investigate out-of-balance entries"),
        Create(tenantId, periodId, 5, "Review period adjustments and supporting documentation")
    ];

    private static PeriodCloseChecklistItem Create(Guid tenantId, Guid periodId, int sortOrder, string title)
    {
        var item = new PeriodCloseChecklistItem { FiscalPeriodId = periodId, SortOrder = sortOrder, Title = title };
        item.AssignTenant(tenantId);
        return item;
    }

    public Result Complete(DateTimeOffset completedAt, string actor)
    {
        if (IsComplete) return Error.Conflict("finance.period_checklist.already_complete", "Checklist item is already complete.");
        IsComplete = true;
        CompletedAt = completedAt;
        CompletedBy = string.IsNullOrWhiteSpace(actor) ? "system" : actor;
        return Result.Success();
    }

    public void ResetForReopen()
    {
        IsComplete = false;
        CompletedAt = null;
        CompletedBy = null;
    }
}
