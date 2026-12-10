using ERP.Modules.Platform.Application.Automation;
using ERP.Modules.Platform.Domain.Automation;
using ERP.SharedKernel.Messaging;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Platform.Infrastructure.Automation;

public sealed class WorkflowEventObserver(IPlatformDbContext db) : IIntegrationEventObserver
{
    public async Task ObserveAsync(IntegrationEventEnvelope integrationEvent, CancellationToken ct = default)
    {
        if (integrationEvent.Topic.EndsWith(".audit-event-recorded", StringComparison.OrdinalIgnoreCase)) return;
        if (!integrationEvent.Topic.StartsWith("erp.", StringComparison.OrdinalIgnoreCase)) return;

        var shortTrigger = integrationEvent.Topic[4..];
        var workflows = await db.Workflows.IgnoreQueryFilters()
            .Where(x => x.TenantId == integrationEvent.TenantId && x.IsActive &&
                        (x.TriggerEvent == integrationEvent.Topic || x.TriggerEvent == shortTrigger))
            .ToListAsync(ct);

        foreach (var workflow in workflows)
        {
            var alreadyRecorded = await db.WorkflowExecutions.IgnoreQueryFilters()
                .AnyAsync(x => x.TenantId == integrationEvent.TenantId && x.WorkflowId == workflow.Id && x.SourceEventId == integrationEvent.EventId, ct);
            if (alreadyRecorded) continue;

            db.WorkflowExecutions.Add(WorkflowExecution.Create(
                integrationEvent.TenantId,
                workflow.Id,
                integrationEvent.EventId,
                shortTrigger,
                workflow.ActionSummary));
        }

        if (workflows.Count > 0) await db.SaveChangesAsync(ct);
    }
}
