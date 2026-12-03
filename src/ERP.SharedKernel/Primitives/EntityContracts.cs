namespace ERP.SharedKernel.Primitives;

public interface ITenantEntity
{
    Guid TenantId { get; }
    void AssignTenant(Guid tenantId);
}

public interface IAuditableEntity
{
    DateTimeOffset CreatedAt { get; }
    string CreatedBy { get; }
    DateTimeOffset? UpdatedAt { get; }
    string? UpdatedBy { get; }

    void SetCreated(DateTimeOffset timestamp, string actor);
    void SetUpdated(DateTimeOffset timestamp, string actor);
}

/// <summary>
/// Marker interface for entities whose mutations emit <see cref="Events.AuditEventRecorded"/>
/// integration events through the transactional outbox.
/// </summary>
public interface IAuditable
{
}
