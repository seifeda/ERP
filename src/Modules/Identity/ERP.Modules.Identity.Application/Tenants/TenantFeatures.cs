using ERP.Modules.Identity.Application.Abstractions;
using ERP.Modules.Identity.Contracts.Events;
using ERP.Modules.Identity.Domain.Tenants;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Identity.Application.Tenants;

public sealed record TenantDto(Guid Id, string Code, string Name, string BaseCurrency, bool IsActive);

public sealed record CreateTenantCommand(string Code, string Name, string BaseCurrency = "USD") : ICommand<TenantDto>;

public sealed class CreateTenantValidator : AbstractValidator<CreateTenantCommand>
{
    public CreateTenantValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.BaseCurrency).NotEmpty().Length(3);
    }
}

public sealed class CreateTenantHandler(IIdentityDbContext db)
    : IRequestHandler<CreateTenantCommand, Result<TenantDto>>
{
    public async Task<Result<TenantDto>> Handle(CreateTenantCommand request, CancellationToken ct)
    {
        var normalized = request.Code.Trim().ToLowerInvariant();
        if (await db.Tenants.IgnoreQueryFilters().AnyAsync(t => t.Code == normalized, ct))
        {
            return Error.Conflict("identity.tenant.duplicate_code", $"Tenant code '{normalized}' already exists.");
        }

        var created = Tenant.Create(Guid.CreateVersion7(), normalized, request.Name, request.BaseCurrency);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var tenant = created.Value;
        db.Tenants.Add(tenant);
        db.StageIntegrationEvent(new TenantProvisioned(tenant.Id, tenant.Code, tenant.Name, tenant.BaseCurrency));
        await db.SaveChangesAsync(ct);

        return new TenantDto(tenant.Id, tenant.Code, tenant.Name, tenant.BaseCurrency, tenant.IsActive);
    }
}

public sealed record GetTenantsQuery : IQuery<IReadOnlyList<TenantDto>>;

public sealed class GetTenantsHandler(IIdentityDbContext db)
    : IRequestHandler<GetTenantsQuery, Result<IReadOnlyList<TenantDto>>>
{
    public async Task<Result<IReadOnlyList<TenantDto>>> Handle(GetTenantsQuery request, CancellationToken ct)
    {
        return await db.Tenants
            .IgnoreQueryFilters()
            .AsNoTracking()
            .OrderBy(t => t.Code)
            .Select(t => new TenantDto(t.Id, t.Code, t.Name, t.BaseCurrency, t.IsActive))
            .ToListAsync(ct);
    }
}
