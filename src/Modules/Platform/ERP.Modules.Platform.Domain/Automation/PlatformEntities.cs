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
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(triggerEvent) || string.IsNullOrWhiteSpace(actionSummary))
            return Error.Validation("platform.workflow.invalid", "Workflow name, trigger event, and task title are required.");
        if (name.Trim().Length > 150 || triggerEvent.Trim().Length > 150 || actionSummary.Trim().Length > 300)
            return Error.Validation("platform.workflow.too_long", "Workflow name, event topic, or task title exceeds its maximum length.");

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

public enum WorkflowExecutionStatus { Open, Completed }

public sealed class WorkflowExecution : AggregateRoot, IAuditable
{
    private WorkflowExecution() { }
    public Guid WorkflowId { get; private set; }
    public Guid SourceEventId { get; private set; }
    public string SourceEvent { get; private set; } = string.Empty;
    public string TaskTitle { get; private set; } = string.Empty;
    public WorkflowExecutionStatus Status { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }

    public static WorkflowExecution Create(Guid tenantId, Guid workflowId, Guid sourceEventId, string sourceEvent, string taskTitle)
    {
        var execution = new WorkflowExecution
        {
            WorkflowId = workflowId,
            SourceEventId = sourceEventId,
            SourceEvent = sourceEvent,
            TaskTitle = taskTitle,
            Status = WorkflowExecutionStatus.Open
        };
        execution.AssignTenant(tenantId);
        return execution;
    }

    public Result Complete(DateTimeOffset completedAt)
    {
        if (Status == WorkflowExecutionStatus.Completed)
            return Error.Conflict("platform.workflow_execution.already_completed", "Workflow task is already completed.");
        Status = WorkflowExecutionStatus.Completed;
        CompletedAt = completedAt;
        return Result.Success();
    }
}
