using ERP.SharedKernel.Messaging;

namespace ERP.Modules.Identity.Contracts.Events;

public sealed record TenantProvisioned(
    Guid TenantId,
    string Code,
    string Name,
    string BaseCurrency)
    : IntegrationEvent(TenantId, "identity", "tenant-provisioned");

public sealed record UserAssignedToRole(
    Guid TenantId,
    Guid UserId,
    Guid RoleId,
    string RoleName)
    : IntegrationEvent(TenantId, "identity", "user-assigned-to-role");
