using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Platform.Domain.Automation;

public sealed class WorkflowDefinition : AggregateRoot, IAuditable
{
    private WorkflowDefinition() { }

    public string Name { get; private set; } = string.Empty;
    public string TriggerEvent { get; private set; } = string.Empty;
    public string ActionSummary { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;

    public static Result<WorkflowDefinition> Create(Guid tenantId, string name, string triggerEvent, string actionSummary)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(triggerEvent))
            return Error.Validation("platform.workflow.invalid", "Workflow name and trigger event are required.");

        var w = new WorkflowDefinition
        {
            Name = name.Trim(),
            TriggerEvent = triggerEvent.Trim(),
            ActionSummary = actionSummary.Trim(),
            IsActive = true
        };
        w.AssignTenant(tenantId);
        return w;
    }
}

public sealed class WebhookSubscription : AggregateRoot, IAuditable
{
    private WebhookSubscription() { }

    public string EventType { get; private set; } = string.Empty;
    public string TargetUrl { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;

    public static Result<WebhookSubscription> Create(Guid tenantId, string eventType, string targetUrl)
    {
        if (string.IsNullOrWhiteSpace(eventType) || !Uri.TryCreate(targetUrl, UriKind.Absolute, out _))
            return Error.Validation("platform.webhook.invalid", "Event type and a valid absolute URL are required.");

        var sub = new WebhookSubscription
        {
            EventType = eventType.Trim(),
            TargetUrl = targetUrl.Trim(),
            IsActive = true
        };
        sub.AssignTenant(tenantId);
        return sub;
    }
}
