using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Identity.Domain.Tenants;

public sealed class Tenant : AggregateRoot, IAuditable
{
    private readonly List<string> _enabledModules = ["*"];

    private Tenant()
    {
    }

    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string BaseCurrency { get; private set; } = "USD";
    public bool IsActive { get; private set; } = true;
    public bool MakerCheckerEnabled { get; private set; } = true;
    public IReadOnlyCollection<string> EnabledModules => _enabledModules.AsReadOnly();

    public static Result<Tenant> Create(
        Guid tenantId,
        string code,
        string name,
        string baseCurrency = "USD",
        bool makerCheckerEnabled = true,
        IEnumerable<string>? enabledModules = null)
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
            IsActive = true,
            MakerCheckerEnabled = makerCheckerEnabled
        };
        tenant.AssignTenant(tenant.Id);

        if (enabledModules is not null)
        {
            tenant.SetEnabledModules(enabledModules);
        }

        return tenant;
    }

    public void SetEnabledModules(IEnumerable<string> modules)
    {
        _enabledModules.Clear();
        foreach (var m in modules
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            _enabledModules.Add(m);
        }

        // Identity is always enabled so tenant/role administration remains accessible
        if (!_enabledModules.Contains("*", StringComparer.OrdinalIgnoreCase)
            && !_enabledModules.Contains("Identity", StringComparer.OrdinalIgnoreCase))
        {
            _enabledModules.Add("Identity");
        }
    }

    public bool IsModuleEnabled(string moduleName) =>
        _enabledModules.Contains("*", StringComparer.OrdinalIgnoreCase)
        || _enabledModules.Contains(moduleName, StringComparer.OrdinalIgnoreCase);

    public void SetMakerChecker(bool enabled) => MakerCheckerEnabled = enabled;
    public void Deactivate() => IsActive = false;
    public void Activate() => IsActive = true;
}
