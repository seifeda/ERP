using ERP.Modules.Finance.Application.Abstractions;
using ERP.Modules.Finance.Contracts.Events;
using ERP.Modules.Finance.Domain.Periods;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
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
            await db.SaveChangesAsync(ct);
            return ToDto(existing);
        }

        var created = FiscalPeriod.Create(tenantContext.TenantId, request.Year, request.Month);
        if (created.IsFailure)
        {
            return created.Error;
        }

        db.FiscalPeriods.Add(created.Value);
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
    IDistributedLockProvider locks) : IRequestHandler<CloseFiscalPeriodCommand, Result>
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
