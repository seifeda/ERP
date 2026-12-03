using ERP.SharedKernel.Messaging;

namespace ERP.Modules.Projects.Contracts.Events;

public sealed record MilestoneCompleted(
    Guid TenantId,
    Guid ProjectId,
    Guid MilestoneId,
    string MilestoneName,
    decimal BillingAmount)
    : IntegrationEvent(TenantId, "projects", "milestone-completed");
