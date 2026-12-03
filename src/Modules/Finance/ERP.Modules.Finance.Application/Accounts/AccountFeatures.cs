using ERP.Modules.Finance.Application.Abstractions;
using ERP.Modules.Finance.Domain.Accounts;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Finance.Application.Accounts;

public sealed record AccountDto(
    Guid Id,
    string Code,
    string Name,
    AccountType Type,
    string Currency,
    Guid? ParentAccountId,
    bool IsPostable,
    bool IsActive);

public sealed record CreateAccountCommand(
    string Code,
    string Name,
    AccountType Type,
    string Currency = "USD",
    Guid? ParentAccountId = null,
    bool IsPostable = true) : ICommand<AccountDto>;

public sealed class CreateAccountValidator : AbstractValidator<CreateAccountCommand>
{
    public CreateAccountValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(32);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Currency).NotEmpty().Length(3);
    }
}

public sealed class CreateAccountHandler(
    IFinanceDbContext db,
    ITenantContext tenantContext,
    ICacheService cache) : IRequestHandler<CreateAccountCommand, Result<AccountDto>>
{
    public async Task<Result<AccountDto>> Handle(CreateAccountCommand request, CancellationToken ct)
    {
        var normalizedCode = request.Code.Trim().ToUpperInvariant();
        var exists = await db.Accounts.AnyAsync(a => a.Code == normalizedCode, ct);
        if (exists)
        {
            return Error.Conflict("finance.account.duplicate_code", $"Account code '{normalizedCode}' already exists.");
        }

        if (request.ParentAccountId is { } parentId)
        {
            var parentExists = await db.Accounts.AnyAsync(a => a.Id == parentId, ct);
            if (!parentExists)
            {
                return Error.NotFound("finance.account.parent_not_found", "Selected parent account was not found.");
            }
        }

        var accountResult = Account.Create(
            tenantContext.TenantId,
            normalizedCode,
            request.Name,
            request.Type,
            request.Currency,
            request.ParentAccountId,
            request.IsPostable);

        if (accountResult.IsFailure)
        {
            return accountResult.Error;
        }

        var account = accountResult.Value;
        db.Accounts.Add(account);
        await db.SaveChangesAsync(ct);

        await cache.RemoveAsync($"finance:{tenantContext.TenantId}:coa", ct);

        return new AccountDto(
            account.Id,
            account.Code,
            account.Name,
            account.Type,
            account.Currency,
            account.ParentAccountId,
            account.IsPostable,
            account.IsActive);
    }
}

public sealed record GetChartOfAccountsQuery(
    string? Search = null,
    AccountType? Type = null,
    bool ActiveOnly = false) : IQuery<IReadOnlyList<AccountDto>>;

public sealed class GetChartOfAccountsHandler(
    IFinanceDbContext db,
    ITenantContext tenantContext,
    ICacheService cache) : IRequestHandler<GetChartOfAccountsQuery, Result<IReadOnlyList<AccountDto>>>
{
    public async Task<Result<IReadOnlyList<AccountDto>>> Handle(GetChartOfAccountsQuery request, CancellationToken ct)
    {
        var cacheKey = $"finance:{tenantContext.TenantId}:coa";
        var all = await cache.GetOrCreateAsync<List<AccountDto>>(
            cacheKey,
            async token => await db.Accounts
                .AsNoTracking()
                .OrderBy(a => a.Code)
                .Select(a => new AccountDto(
                    a.Id,
                    a.Code,
                    a.Name,
                    a.Type,
                    a.Currency,
                    a.ParentAccountId,
                    a.IsPostable,
                    a.IsActive))
                .ToListAsync(token),
            TimeSpan.FromMinutes(10),
            ct);

        IEnumerable<AccountDto> filtered = all;
        if (request.ActiveOnly)
        {
            filtered = filtered.Where(a => a.IsActive);
        }

        if (request.Type is { } t)
        {
            filtered = filtered.Where(a => a.Type == t);
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            filtered = filtered.Where(a =>
                a.Code.Contains(term, StringComparison.OrdinalIgnoreCase)
                || a.Name.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        return filtered.ToList();
    }
}
