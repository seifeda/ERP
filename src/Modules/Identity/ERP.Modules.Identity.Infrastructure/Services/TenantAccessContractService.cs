using ERP.Modules.Identity.Application.Abstractions;
using ERP.Modules.Identity.Contracts;
using ERP.SharedKernel.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Identity.Infrastructure.Services;

public sealed class TenantAccessContractService(
    IIdentityDbContext db,
    ICacheService cache) : ITenantAccessContract
{
    private sealed record CachedTenantConfig(bool MakerCheckerEnabled, List<string> EnabledModules);

    public async Task<bool> IsModuleEnabledAsync(Guid tenantId, string moduleName, CancellationToken ct = default)
    {
        if (string.Equals(moduleName, "Identity", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var cfg = await GetConfigAsync(tenantId, ct);
        return cfg.EnabledModules.Contains("*", StringComparer.OrdinalIgnoreCase)
            || cfg.EnabledModules.Contains(moduleName, StringComparer.OrdinalIgnoreCase);
    }

    public async Task<bool> IsMakerCheckerEnabledAsync(Guid tenantId, CancellationToken ct = default)
    {
        var cfg = await GetConfigAsync(tenantId, ct);
        return cfg.MakerCheckerEnabled;
    }

    public async Task<IReadOnlySet<string>> GetEnabledModulesAsync(Guid tenantId, CancellationToken ct = default)
    {
        var cfg = await GetConfigAsync(tenantId, ct);
        return cfg.EnabledModules.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private async Task<CachedTenantConfig> GetConfigAsync(Guid tenantId, CancellationToken ct)
    {
        if (tenantId == Guid.Empty)
        {
            return new CachedTenantConfig(true, ["*"]);
        }

        return await cache.GetOrCreateAsync(
            $"identity:tenant-access:{tenantId}",
            async token =>
            {
                var tenant = await db.Tenants
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(t => t.Id == tenantId, token);

                if (tenant is null)
                {
                    // Unprovisioned dev tenant defaults to all modules + maker-checker enabled
                    return new CachedTenantConfig(true, ["*"]);
                }

                return new CachedTenantConfig(tenant.MakerCheckerEnabled, tenant.EnabledModules.ToList());
            },
            TimeSpan.FromMinutes(5),
            ct);
    }
}
