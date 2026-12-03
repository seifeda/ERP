using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Identity.Domain.Tenants;

public sealed class Tenant : AggregateRoot, IAuditable
{
    private Tenant()
    {
    }

    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string BaseCurrency { get; private set; } = "USD";
    public bool IsActive { get; private set; } = true;

    public static Result<Tenant> Create(Guid tenantId, string code, string name, string baseCurrency = "USD")
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return Error.Validation("identity.tenant.code_required", "Tenant code is required.");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return Error.Validation("identity.tenant.name_required", "Tenant name is required.");
        }

        if (string.IsNullOrWhiteSpace(baseCurrency) || baseCurrency.Trim().Length != 3)
        {
            return Error.Validation("identity.tenant.currency_invalid", "Base currency must be a 3-letter ISO code.");
        }

        var tenant = new Tenant
        {
            Id = tenantId == Guid.Empty ? Guid.CreateVersion7() : tenantId,
            Code = code.Trim().ToLowerInvariant(),
            Name = name.Trim(),
            BaseCurrency = baseCurrency.Trim().ToUpperInvariant(),
            IsActive = true
        };
        tenant.AssignTenant(tenant.Id);

        return tenant;
    }

    public void Deactivate() => IsActive = false;
    public void Activate() => IsActive = true;
}
