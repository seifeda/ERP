using ERP.Modules.Identity.Application.Abstractions;
using ERP.Modules.Identity.Contracts.Events;
using ERP.Modules.Identity.Domain.Tenants;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Identity.Application.Tenants;

public sealed record TenantDto(
    Guid Id,
    string Code,
    string Name,
    string BaseCurrency,
    bool IsActive,
    bool MakerCheckerEnabled,
    IReadOnlyList<string> EnabledModules);

public sealed record CreateTenantCommand(
    string Code,
    string Name,
    string BaseCurrency = "USD",
    bool MakerCheckerEnabled = true,
    IReadOnlyList<string>? EnabledModules = null) : ICommand<TenantDto>;

public sealed class CreateTenantValidator : AbstractValidator<CreateTenantCommand>
{
    public CreateTenantValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.BaseCurrency).NotEmpty().Length(3);
    }
}

public sealed class CreateTenantHandler(IIdentityDbContext db, ICacheService cache)
    : IRequestHandler<CreateTenantCommand, Result<TenantDto>>
{
    public async Task<Result<TenantDto>> Handle(CreateTenantCommand request, CancellationToken ct)
    {
        var normalized = request.Code.Trim().ToLowerInvariant();
        if (await db.Tenants.IgnoreQueryFilters().AnyAsync(t => t.Code == normalized, ct))
        {
            return Error.Conflict("identity.tenant.duplicate_code", $"Tenant code '{normalized}' already exists.");
        }

        var created = Tenant.Create(
            Guid.CreateVersion7(),
            normalized,
            request.Name,
            request.BaseCurrency,
            request.MakerCheckerEnabled,
            request.EnabledModules);

        if (created.IsFailure)
        {
            return created.Error;
        }

        var tenant = created.Value;
        db.Tenants.Add(tenant);
        db.StageIntegrationEvent(new TenantProvisioned(tenant.Id, tenant.Code, tenant.Name, tenant.BaseCurrency));
        await db.SaveChangesAsync(ct);
        await cache.RemoveAsync($"identity:tenant-access:{tenant.Id}", ct);

        return ToDto(tenant);
    }

    internal static TenantDto ToDto(Tenant t) =>
        new(t.Id, t.Code, t.Name, t.BaseCurrency, t.IsActive, t.MakerCheckerEnabled, t.EnabledModules.ToList());
}

public sealed record UpdateTenantConfigCommand(
    Guid TenantId,
    bool MakerCheckerEnabled,
    IReadOnlyList<string> EnabledModules) : ICommand<TenantDto>;

public sealed class UpdateTenantConfigHandler(IIdentityDbContext db, ICacheService cache)
    : IRequestHandler<UpdateTenantConfigCommand, Result<TenantDto>>
{
    public async Task<Result<TenantDto>> Handle(UpdateTenantConfigCommand request, CancellationToken ct)
    {
        var tenant = await db.Tenants.IgnoreQueryFilters().FirstOrDefaultAsync(t => t.Id == request.TenantId, ct);
        if (tenant is null)
        {
            return Error.NotFound("identity.tenant.not_found", "Tenant was not found.");
        }

        tenant.SetMakerChecker(request.MakerCheckerEnabled);
        tenant.SetEnabledModules(request.EnabledModules);
        await db.SaveChangesAsync(ct);
        await cache.RemoveAsync($"identity:tenant-access:{tenant.Id}", ct);

        return CreateTenantHandler.ToDto(tenant);
    }
}

public sealed record GetTenantsQuery : IQuery<IReadOnlyList<TenantDto>>;

public sealed class GetTenantsHandler(IIdentityDbContext db)
    : IRequestHandler<GetTenantsQuery, Result<IReadOnlyList<TenantDto>>>
{
    public async Task<Result<IReadOnlyList<TenantDto>>> Handle(GetTenantsQuery request, CancellationToken ct)
    {
        var tenants = await db.Tenants
            .IgnoreQueryFilters()
            .AsNoTracking()
            .OrderBy(t => t.Code)
            .ToListAsync(ct);

        return tenants.Select(CreateTenantHandler.ToDto).ToList();
    }
}
