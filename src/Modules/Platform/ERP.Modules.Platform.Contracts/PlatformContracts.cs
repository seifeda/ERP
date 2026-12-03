using ERP.SharedKernel.Messaging;

namespace ERP.Modules.Platform.Contracts;

public static class PlatformPermissions
{
    public const string WorkflowsRead = "platform.workflows.read";
    public const string WorkflowsWrite = "platform.workflows.write";
}

public sealed record WorkflowTriggered(Guid TenantId, Guid WorkflowId, string Name, string TriggerEvent)
    : IntegrationEvent(TenantId, "platform", "workflow-triggered");
