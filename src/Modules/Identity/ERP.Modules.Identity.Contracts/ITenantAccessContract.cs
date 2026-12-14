namespace ERP.Modules.Identity.Contracts;

public interface ITenantAccessContract
{
    Task<bool> IsModuleEnabledAsync(Guid tenantId, string moduleName, CancellationToken ct = default);
    Task<bool> IsMakerCheckerEnabledAsync(Guid tenantId, CancellationToken ct = default);
    Task<IReadOnlySet<string>> GetEnabledModulesAsync(Guid tenantId, CancellationToken ct = default);
}
