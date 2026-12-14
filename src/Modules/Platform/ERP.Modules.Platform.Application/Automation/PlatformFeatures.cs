using ERP.Modules.Platform.Domain.Automation;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Platform.Application.Automation;

public interface IPlatformDbContext
{
    DbSet<WorkflowDefinition> Workflows { get; }
    DbSet<WebhookSubscription> Webhooks { get; }
    DbSet<WorkflowExecution> WorkflowExecutions { get; }
    DbSet<WebhookDelivery> WebhookDeliveries { get; }
    DbSet<DocumentAttachment> DocumentAttachments { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public sealed record WorkflowDto(Guid Id, string Name, string TriggerEvent, string ActionSummary, bool IsActive);
public sealed record WebhookDto(Guid Id, string EventType, string TargetUrl, bool IsActive);
public sealed record WorkflowExecutionDto(Guid Id, Guid WorkflowId, Guid SourceEventId, string SourceEvent, string TaskTitle, WorkflowExecutionStatus Status, DateTimeOffset CreatedAt, DateTimeOffset? CompletedAt);

public sealed record CreateWorkflowCommand(string Name, string TriggerEvent, string ActionSummary) : ICommand<WorkflowDto>;
public sealed class CreateWorkflowHandler(IPlatformDbContext db, ITenantContext tenantContext) : IRequestHandler<CreateWorkflowCommand, Result<WorkflowDto>>
{
    public async Task<Result<WorkflowDto>> Handle(CreateWorkflowCommand request, CancellationToken ct)
    {
        var res = WorkflowDefinition.Create(tenantContext.TenantId, request.Name, request.TriggerEvent, request.ActionSummary);
        if (res.IsFailure) return res.Error;
        var w = res.Value;
        db.Workflows.Add(w);
        await db.SaveChangesAsync(ct);
        return new WorkflowDto(w.Id, w.Name, w.TriggerEvent, w.ActionSummary, w.IsActive);
    }
}

public sealed record GetWorkflowsQuery : IQuery<IReadOnlyList<WorkflowDto>>;
public sealed class GetWorkflowsHandler(IPlatformDbContext db) : IRequestHandler<GetWorkflowsQuery, Result<IReadOnlyList<WorkflowDto>>>
{
    public async Task<Result<IReadOnlyList<WorkflowDto>>> Handle(GetWorkflowsQuery request, CancellationToken ct) =>
        await db.Workflows.AsNoTracking().Select(w => new WorkflowDto(w.Id, w.Name, w.TriggerEvent, w.ActionSummary, w.IsActive)).ToListAsync(ct);
}

public sealed record CreateWebhookCommand(string EventType, string TargetUrl) : ICommand<WebhookDto>;
public sealed class CreateWebhookHandler(IPlatformDbContext db, ITenantContext tenantContext) : IRequestHandler<CreateWebhookCommand, Result<WebhookDto>>
{
    public async Task<Result<WebhookDto>> Handle(CreateWebhookCommand request, CancellationToken ct)
    {
        var res = WebhookSubscription.Create(tenantContext.TenantId, request.EventType, request.TargetUrl);
        if (res.IsFailure) return res.Error;
        var s = res.Value;
        db.Webhooks.Add(s);
        await db.SaveChangesAsync(ct);
        return new WebhookDto(s.Id, s.EventType, s.TargetUrl, s.IsActive);
    }
}

public sealed record GetWebhooksQuery : IQuery<IReadOnlyList<WebhookDto>>;
public sealed class GetWebhooksHandler(IPlatformDbContext db) : IRequestHandler<GetWebhooksQuery, Result<IReadOnlyList<WebhookDto>>>
{
    public async Task<Result<IReadOnlyList<WebhookDto>>> Handle(GetWebhooksQuery request, CancellationToken ct) =>
        await db.Webhooks.AsNoTracking().Select(s => new WebhookDto(s.Id, s.EventType, s.TargetUrl, s.IsActive)).ToListAsync(ct);
}

public sealed record GetWorkflowExecutionsQuery : IQuery<IReadOnlyList<WorkflowExecutionDto>>;
public sealed class GetWorkflowExecutionsHandler(IPlatformDbContext db) : IRequestHandler<GetWorkflowExecutionsQuery, Result<IReadOnlyList<WorkflowExecutionDto>>>
{
    public async Task<Result<IReadOnlyList<WorkflowExecutionDto>>> Handle(GetWorkflowExecutionsQuery request, CancellationToken ct) =>
        await db.WorkflowExecutions.AsNoTracking().OrderByDescending(x => x.CreatedAt)
            .Take(100).Select(x => new WorkflowExecutionDto(x.Id, x.WorkflowId, x.SourceEventId, x.SourceEvent, x.TaskTitle, x.Status, x.CreatedAt, x.CompletedAt)).ToListAsync(ct);
}

public sealed record CompleteWorkflowExecutionCommand(Guid Id) : ICommand;
public sealed class CompleteWorkflowExecutionHandler(IPlatformDbContext db, IDateTimeProvider clock) : IRequestHandler<CompleteWorkflowExecutionCommand, Result>
{
    public async Task<Result> Handle(CompleteWorkflowExecutionCommand request, CancellationToken ct)
    {
        var task = await db.WorkflowExecutions.FirstOrDefaultAsync(x => x.Id == request.Id, ct);
        if (task is null) return Error.NotFound("platform.workflow_execution.not_found", "Workflow task was not found.");
        var result = task.Complete(clock.UtcNow);
        if (result.IsFailure) return result;
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}
