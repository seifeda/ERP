using ERP.SharedKernel.Messaging;

namespace ERP.Modules.Compliance.Contracts;

public static class CompliancePermissions
{
    public const string RisksRead = "compliance.risks.read";
    public const string RisksWrite = "compliance.risks.write";
    public const string SodEvaluate = "compliance.sod.evaluate";
}

public sealed record SodViolationDetected(Guid TenantId, string ActorId, string RoleA, string RoleB)
    : IntegrationEvent(TenantId, "compliance", "sod-violation-detected");
