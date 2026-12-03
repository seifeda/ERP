using ERP.SharedKernel.Messaging;

namespace ERP.Modules.Assets.Contracts;

public static class AssetsPermissions
{
    public const string AssetsRead = "assets.read";
    public const string AssetsWrite = "assets.write";
    public const string DepreciationRun = "assets.depreciation.run";
}

public sealed record DepreciationPosted(Guid TenantId, int AssetsDepreciated, decimal TotalAmount)
    : IntegrationEvent(TenantId, "assets", "depreciation-posted");
