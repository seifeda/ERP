using ERP.Modules.Finance.Application.Abstractions;
using ERP.Modules.Finance.Contracts.Events;
using ERP.Modules.Finance.Domain.Periods;
using ERP.Modules.Identity.Contracts;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using ERP.SharedKernel.Security;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Finance.Application.Periods;

public sealed record FiscalPeriodDto(
    Guid Id,
    int Year,
    int Month,
    bool IsClosed,
    DateTimeOffset? ClosedAt,
    string? ClosedBy);

public sealed record PeriodCloseChecklistItemDto(Guid Id, Guid FiscalPeriodId, int SortOrder, string Title, bool IsComplete, DateTimeOffset? CompletedAt, string? CompletedBy);

public sealed record OpenFiscalPeriodCommand(int Year, int Month) : ICommand<FiscalPeriodDto>;

public sealed class OpenFiscalPeriodValidator : AbstractValidator<OpenFiscalPeriodCommand>
{
    public OpenFiscalPeriodValidator()
    {
        RuleFor(x => x.Year).InclusiveBetween(2000, 2100);
        RuleFor(x => x.Month).InclusiveBetween(1, 12);
    }
}

public sealed class OpenFiscalPeriodHandler(
    IFinanceDbContext db,
    ITenantContext tenantContext) : IRequestHandler<OpenFiscalPeriodCommand, Result<FiscalPeriodDto>>
{
    public async Task<Result<FiscalPeriodDto>> Handle(OpenFiscalPeriodCommand request, CancellationToken ct)
    {
        var existing = await db.FiscalPeriods
            .FirstOrDefaultAsync(p => p.Year == request.Year && p.Month == request.Month, ct);

        if (existing is not null)
        {
            if (!existing.IsClosed)
            {
                return Error.Conflict("finance.period.already_open", $"Period {existing.DisplayName} is already open.");
            }

            existing.Reopen();
            var checklist = await db.PeriodCloseChecklistItems.Where(x => x.FiscalPeriodId == existing.Id).ToListAsync(ct);
            if (checklist.Count == 0) db.PeriodCloseChecklistItems.AddRange(PeriodCloseChecklistItem.CreateDefaults(tenantContext.TenantId, existing.Id));
            else foreach (var item in checklist) item.ResetForReopen();
            await db.SaveChangesAsync(ct);
            return ToDto(existing);
        }

        var created = FiscalPeriod.Create(tenantContext.TenantId, request.Year, request.Month);
        if (created.IsFailure)
        {
            return created.Error;
        }

        db.FiscalPeriods.Add(created.Value);
        db.PeriodCloseChecklistItems.AddRange(PeriodCloseChecklistItem.CreateDefaults(tenantContext.TenantId, created.Value.Id));
        await db.SaveChangesAsync(ct);
        return ToDto(created.Value);
    }

    private static FiscalPeriodDto ToDto(FiscalPeriod p) =>
        new(p.Id, p.Year, p.Month, p.IsClosed, p.ClosedAt, p.ClosedBy);
}

public sealed record CloseFiscalPeriodCommand(Guid PeriodId) : ICommand;

public sealed class CloseFiscalPeriodHandler(
    IFinanceDbContext db,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    IDistributedLockProvider locks,
    ITenantAccessContract tenantAccess) : IRequestHandler<CloseFiscalPeriodCommand, Result>
{
    public async Task<Result> Handle(CloseFiscalPeriodCommand request, CancellationToken ct)
    {
        await using var lease = await locks.TryAcquireAsync(
            $"finance:{tenantContext.TenantId}:period:{request.PeriodId}",
            TimeSpan.FromSeconds(15),
            ct);

        if (lease is null)
        {
            return Error.Conflict("finance.period.busy", "Another period-close operation is currently in progress.");
        }

        var period = await db.FiscalPeriods.FirstOrDefaultAsync(p => p.Id == request.PeriodId, ct);
        if (period is null)
        {
            return Error.NotFound("finance.period.not_found", "Fiscal period not found.");
        }

        var makerCheckerEnabled = await tenantAccess.IsMakerCheckerEnabledAsync(tenantContext.TenantId, ct);
        var dualControl = MakerCheckerPolicy.EnsureDualControl(
            makerCheckerEnabled,
            period.CreatedBy,
            currentUser.UserId,
            "closing");
        if (dualControl.IsFailure)
        {
            return dualControl;
        }

        var checklist = await db.PeriodCloseChecklistItems.Where(x => x.FiscalPeriodId == period.Id).OrderBy(x => x.SortOrder).ToListAsync(ct);
        if (checklist.Count == 0 || checklist.Any(x => !x.IsComplete))
        {
            return Error.Conflict("finance.period.checklist_incomplete", "Complete every period-close checklist item before closing this period.");
        }

        var closeResult = period.Close(clock.UtcNow, currentUser.UserId);
        if (closeResult.IsFailure)
        {
            return closeResult;
        }

        db.StageIntegrationEvent(new FiscalPeriodClosed(tenantContext.TenantId, period.Id, period.Year, period.Month));
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record GetPeriodCloseChecklistQuery(Guid PeriodId) : IQuery<IReadOnlyList<PeriodCloseChecklistItemDto>>;
public sealed class GetPeriodCloseChecklistHandler(IFinanceDbContext db) : IRequestHandler<GetPeriodCloseChecklistQuery, Result<IReadOnlyList<PeriodCloseChecklistItemDto>>>
{
    public async Task<Result<IReadOnlyList<PeriodCloseChecklistItemDto>>> Handle(GetPeriodCloseChecklistQuery request, CancellationToken ct)
    {
        if (!await db.FiscalPeriods.AnyAsync(x => x.Id == request.PeriodId, ct)) return Error.NotFound("finance.period.not_found", "Fiscal period not found.");
        return await db.PeriodCloseChecklistItems.AsNoTracking().Where(x => x.FiscalPeriodId == request.PeriodId).OrderBy(x => x.SortOrder)
            .Select(x => new PeriodCloseChecklistItemDto(x.Id, x.FiscalPeriodId, x.SortOrder, x.Title, x.IsComplete, x.CompletedAt, x.CompletedBy)).ToListAsync(ct);
    }
}

public sealed record CompletePeriodCloseChecklistItemCommand(Guid ItemId) : ICommand;
public sealed class CompletePeriodCloseChecklistItemHandler(IFinanceDbContext db, ICurrentUser currentUser, IDateTimeProvider clock)
    : IRequestHandler<CompletePeriodCloseChecklistItemCommand, Result>
{
    public async Task<Result> Handle(CompletePeriodCloseChecklistItemCommand request, CancellationToken ct)
    {
        var item = await db.PeriodCloseChecklistItems.FirstOrDefaultAsync(x => x.Id == request.ItemId, ct);
        if (item is null) return Error.NotFound("finance.period_checklist.not_found", "Checklist item was not found.");
        var period = await db.FiscalPeriods.FirstOrDefaultAsync(x => x.Id == item.FiscalPeriodId, ct);
        if (period is null) return Error.NotFound("finance.period.not_found", "Fiscal period not found.");
        if (period.IsClosed) return Error.Conflict("finance.period_checklist.period_closed", "Reopen the fiscal period before changing its checklist.");
        var result = item.Complete(clock.UtcNow, currentUser.UserId);
        if (result.IsFailure) return result;
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record GetFiscalPeriodsQuery : IQuery<IReadOnlyList<FiscalPeriodDto>>;

public sealed class GetFiscalPeriodsHandler(IFinanceDbContext db)
    : IRequestHandler<GetFiscalPeriodsQuery, Result<IReadOnlyList<FiscalPeriodDto>>>
{
    public async Task<Result<IReadOnlyList<FiscalPeriodDto>>> Handle(GetFiscalPeriodsQuery request, CancellationToken ct)
    {
        return await db.FiscalPeriods
            .AsNoTracking()
            .OrderByDescending(p => p.Year)
            .ThenByDescending(p => p.Month)
            .Select(p => new FiscalPeriodDto(p.Id, p.Year, p.Month, p.IsClosed, p.ClosedAt, p.ClosedBy))
            .ToListAsync(ct);
    }
}
