using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Compliance.Domain.Governance;

public sealed class AuditLogEntry : AggregateRoot
{
    private AuditLogEntry() { }

    public string Module { get; private set; } = string.Empty;
    public string Action { get; private set; } = string.Empty;
    public string ActorId { get; private set; } = string.Empty;
    public string EntityReference { get; private set; } = string.Empty;
    public string Details { get; private set; } = string.Empty;
    public DateTimeOffset OccurredAt { get; private set; }

    public static Result<AuditLogEntry> Record(
        Guid tenantId, string module, string action, string actorId, string entityReference, string details, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(module) || string.IsNullOrWhiteSpace(action))
            return Error.Validation("compliance.audit.invalid", "Module and action are required.");

        var entry = new AuditLogEntry
        {
            Module = module.Trim(),
            Action = action.Trim(),
            ActorId = string.IsNullOrWhiteSpace(actorId) ? "system" : actorId.Trim(),
            EntityReference = entityReference.Trim(),
            Details = details.Trim(),
            OccurredAt = now
        };
        entry.AssignTenant(tenantId);
        return entry;
    }
}
