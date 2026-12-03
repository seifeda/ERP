using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Finance.Domain.Periods;

public sealed class FiscalPeriod : AggregateRoot, IAuditable
{
    private FiscalPeriod()
    {
    }

    public int Year { get; private set; }
    public int Month { get; private set; }
    public bool IsClosed { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public string? ClosedBy { get; private set; }

    public string DisplayName => $"{Year}-{Month:D2}";

    public static Result<FiscalPeriod> Create(Guid tenantId, int year, int month)
    {
        if (year < 2000 || year > 2100)
        {
            return Error.Validation("finance.period.year_invalid", "Fiscal year must be between 2000 and 2100.");
        }

        if (month < 1 || month > 12)
        {
            return Error.Validation("finance.period.month_invalid", "Fiscal month must be between 1 and 12.");
        }

        var period = new FiscalPeriod
        {
            Year = year,
            Month = month,
            IsClosed = false
        };
        period.AssignTenant(tenantId);

        return period;
    }

    public Result Close(DateTimeOffset closedAt, string actor)
    {
        if (IsClosed)
        {
            return Error.Conflict("finance.period.already_closed", $"Period {DisplayName} is already closed.");
        }

        IsClosed = true;
        ClosedAt = closedAt;
        ClosedBy = actor;
        return Result.Success();
    }

    public Result Reopen()
    {
        if (!IsClosed)
        {
            return Error.Conflict("finance.period.already_open", $"Period {DisplayName} is already open.");
        }

        IsClosed = false;
        ClosedAt = null;
        ClosedBy = null;
        return Result.Success();
    }
}
