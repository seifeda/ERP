namespace ERP.SharedKernel.Primitives;

public abstract class AggregateRoot : Entity, ITenantEntity, IAuditableEntity
{
    protected AggregateRoot()
    {
    }

    protected AggregateRoot(Guid id) : base(id)
    {
    }

    public Guid TenantId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string CreatedBy { get; private set; } = string.Empty;
    public DateTimeOffset? UpdatedAt { get; private set; }
    public string? UpdatedBy { get; private set; }

    /// <summary>
    /// Optimistic concurrency token mapped to PostgreSQL <c>xmin</c> system column.
    /// </summary>
    public uint RowVersion { get; private set; }

    public void AssignTenant(Guid tenantId)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("TenantId cannot be empty.", nameof(tenantId));
        }

        TenantId = tenantId;
    }

    public void SetCreated(DateTimeOffset timestamp, string actor)
    {
        CreatedAt = timestamp;
        CreatedBy = actor;
    }

    public void SetUpdated(DateTimeOffset timestamp, string actor)
    {
        UpdatedAt = timestamp;
        UpdatedBy = actor;
    }
}
