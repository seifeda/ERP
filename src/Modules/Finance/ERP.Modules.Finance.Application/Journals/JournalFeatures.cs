using ERP.Modules.Finance.Application.Abstractions;
using ERP.Modules.Finance.Contracts.Events;
using ERP.Modules.Finance.Domain.Journals;
using ERP.Modules.Identity.Contracts;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using ERP.SharedKernel.Security;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Finance.Application.Journals;

public sealed record JournalLineInput(
    Guid AccountId,
    decimal Debit,
    decimal Credit,
    string? Description = null,
    string? CostCenterCode = null);

public sealed record JournalLineDto(
    Guid Id,
    Guid AccountId,
    string AccountCode,
    string AccountName,
    decimal Debit,
    decimal Credit,
    string? Description,
    string? CostCenterCode);

public sealed record JournalEntryDto(
    Guid Id,
    string EntryNumber,
    DateOnly EntryDate,
    string Reference,
    string? Description,
    string Currency,
    JournalStatus Status,
    decimal TotalDebit,
    decimal TotalCredit,
    DateTimeOffset? PostedAt,
    string? PostedBy,
    IReadOnlyList<JournalLineDto> Lines);

public sealed record CreateJournalEntryCommand(
    DateOnly EntryDate,
    string Reference,
    string? Description,
    string Currency,
    IReadOnlyList<JournalLineInput> Lines,
    bool PostImmediately = false) : ICommand<JournalEntryDto>;

public sealed class CreateJournalEntryValidator : AbstractValidator<CreateJournalEntryCommand>
{
    public CreateJournalEntryValidator()
    {
        RuleFor(x => x.Reference).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Currency).NotEmpty().Length(3);
        RuleFor(x => x.Lines).NotNull().Must(l => l.Count >= 2)
            .WithMessage("A journal entry must contain at least two lines.");
    }
}

public sealed class CreateJournalEntryHandler(
    IFinanceDbContext db,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IRequestHandler<CreateJournalEntryCommand, Result<JournalEntryDto>>
{
    public async Task<Result<JournalEntryDto>> Handle(CreateJournalEntryCommand request, CancellationToken ct)
    {
        var count = await db.JournalEntries.CountAsync(ct);
        var entryNumber = $"JE-{request.EntryDate:yyyyMM}-{count + 1:D4}";

        var draftResult = JournalEntry.CreateDraft(
            tenantContext.TenantId,
            entryNumber,
            request.EntryDate,
            request.Reference,
            request.Description,
            request.Currency);

        if (draftResult.IsFailure)
        {
            return draftResult.Error;
        }

        var entry = draftResult.Value;
        foreach (var line in request.Lines)
        {
            var addResult = entry.AddLine(line.AccountId, line.Debit, line.Credit, line.Description, line.CostCenterCode);
            if (addResult.IsFailure)
            {
                return addResult.Error;
            }
        }

        var accountIds = entry.Lines.Select(l => l.AccountId).Distinct().ToList();
        var accounts = await db.Accounts
            .Where(a => accountIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, ct);

        if (request.PostImmediately)
        {
            var period = await db.FiscalPeriods
                .FirstOrDefaultAsync(p => p.Year == entry.EntryDate.Year && p.Month == entry.EntryDate.Month, ct);

            var postResult = entry.Post(period, accounts, clock.UtcNow, currentUser.UserId);
            if (postResult.IsFailure)
            {
                return postResult.Error;
            }

            db.StageIntegrationEvent(new JournalPosted(
                tenantContext.TenantId,
                entry.Id,
                entry.EntryNumber,
                entry.Reference,
                entry.EntryDate,
                entry.Currency,
                entry.TotalDebit,
                entry.TotalCredit));
        }

        db.JournalEntries.Add(entry);
        await db.SaveChangesAsync(ct);

        return new JournalEntryDto(
            entry.Id,
            entry.EntryNumber,
            entry.EntryDate,
            entry.Reference,
            entry.Description,
            entry.Currency,
            entry.Status,
            entry.TotalDebit,
            entry.TotalCredit,
            entry.PostedAt,
            entry.PostedBy,
            entry.Lines.Select(l =>
            {
                accounts.TryGetValue(l.AccountId, out var acc);
                return new JournalLineDto(
                    l.Id,
                    l.AccountId,
                    acc?.Code ?? string.Empty,
                    acc?.Name ?? string.Empty,
                    l.Debit,
                    l.Credit,
                    l.Description,
                    l.CostCenterCode);
            }).ToList());
    }
}

public sealed record PostJournalEntryCommand(Guid JournalEntryId) : ICommand;

public sealed class PostJournalEntryHandler(
    IFinanceDbContext db,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    ITenantAccessContract tenantAccess) : IRequestHandler<PostJournalEntryCommand, Result>
{
    public async Task<Result> Handle(PostJournalEntryCommand request, CancellationToken ct)
    {
        var entry = await db.JournalEntries
            .Include(j => j.Lines)
            .FirstOrDefaultAsync(j => j.Id == request.JournalEntryId, ct);

        if (entry is null)
        {
            return Error.NotFound("finance.journal.not_found", "Journal entry was not found.");
        }

        var makerCheckerEnabled = await tenantAccess.IsMakerCheckerEnabledAsync(tenantContext.TenantId, ct);
        var dualControl = MakerCheckerPolicy.EnsureDualControl(
            makerCheckerEnabled,
            entry.CreatedBy,
            currentUser.UserId,
            "posting");
        if (dualControl.IsFailure)
        {
            return dualControl;
        }

        var period = await db.FiscalPeriods
            .FirstOrDefaultAsync(p => p.Year == entry.EntryDate.Year && p.Month == entry.EntryDate.Month, ct);

        var accountIds = entry.Lines.Select(l => l.AccountId).Distinct().ToList();
        var accounts = await db.Accounts
            .Where(a => accountIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, ct);

        var postResult = entry.Post(period, accounts, clock.UtcNow, currentUser.UserId);
        if (postResult.IsFailure)
        {
            return postResult;
        }

        db.StageIntegrationEvent(new JournalPosted(
            tenantContext.TenantId,
            entry.Id,
            entry.EntryNumber,
            entry.Reference,
            entry.EntryDate,
            entry.Currency,
            entry.TotalDebit,
            entry.TotalCredit));

        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record GetJournalEntriesQuery(JournalStatus? Status = null) : IQuery<IReadOnlyList<JournalEntryDto>>;

public sealed class GetJournalEntriesHandler(IFinanceDbContext db)
    : IRequestHandler<GetJournalEntriesQuery, Result<IReadOnlyList<JournalEntryDto>>>
{
    public async Task<Result<IReadOnlyList<JournalEntryDto>>> Handle(GetJournalEntriesQuery request, CancellationToken ct)
    {
        var query = db.JournalEntries.AsNoTracking().Include(j => j.Lines).AsQueryable();
        if (request.Status is { } status)
        {
            query = query.Where(j => j.Status == status);
        }

        var entries = await query
            .OrderByDescending(j => j.EntryDate)
            .ThenByDescending(j => j.EntryNumber)
            .Take(100)
            .ToListAsync(ct);

        var accountMap = await db.Accounts
            .AsNoTracking()
            .ToDictionaryAsync(a => a.Id, a => (a.Code, a.Name), ct);

        return entries.Select(e => new JournalEntryDto(
            e.Id,
            e.EntryNumber,
            e.EntryDate,
            e.Reference,
            e.Description,
            e.Currency,
            e.Status,
            e.TotalDebit,
            e.TotalCredit,
            e.PostedAt,
            e.PostedBy,
            e.Lines.Select(l =>
            {
                accountMap.TryGetValue(l.AccountId, out var info);
                return new JournalLineDto(
                    l.Id,
                    l.AccountId,
                    info.Code ?? string.Empty,
                    info.Name ?? string.Empty,
                    l.Debit,
                    l.Credit,
                    l.Description,
                    l.CostCenterCode);
            }).ToList())).ToList();
    }
}
