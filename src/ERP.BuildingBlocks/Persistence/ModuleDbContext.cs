using System.Text.Json;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Events;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace ERP.BuildingBlocks.Persistence;

public abstract class ModuleDbContext(
    DbContextOptions options,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : DbContext(options)
{
    private static readonly JsonSerializerOptions AuditJsonOptions = new(JsonSerializerDefaults.Web);

    protected abstract string Schema { get; }

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();

    public void StageIntegrationEvent(IIntegrationEvent integrationEvent)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        OutboxMessages.Add(new OutboxMessage
        {
            Id = integrationEvent.EventId,
            TenantId = integrationEvent.TenantId,
            Topic = $"erp.{integrationEvent.Module}.{integrationEvent.EventName}",
            EventType = integrationEvent.GetType().AssemblyQualifiedName ?? integrationEvent.GetType().FullName!,
            PayloadJson = JsonSerializer.Serialize(integrationEvent, integrationEvent.GetType(), AuditJsonOptions),
            OccurredAt = integrationEvent.OccurredAt
        });
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<OutboxMessage>(b =>
        {
            b.ToTable("outbox_messages");
            b.HasKey(x => x.Id);
            b.Property(x => x.Topic).HasMaxLength(200).IsRequired();
            b.Property(x => x.EventType).HasMaxLength(300).IsRequired();
            b.Property(x => x.PayloadJson).IsRequired();
            b.HasIndex(x => x.ProcessedAt).HasFilter("processed_at IS NULL");
        });

        modelBuilder.Entity<InboxMessage>(b =>
        {
            b.ToTable("inbox_messages");
            b.HasKey(x => new { x.EventId, x.Consumer });
            b.Property(x => x.Consumer).HasMaxLength(200).IsRequired();
        });

        var isNpgsql = Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (typeof(ITenantEntity).IsAssignableFrom(entityType.ClrType))
            {
                var method = typeof(ModuleDbContext)
                    .GetMethod(nameof(ConfigureTenantFilter), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                    .MakeGenericMethod(entityType.ClrType);
                method.Invoke(this, [modelBuilder]);
            }

            if (isNpgsql && typeof(AggregateRoot).IsAssignableFrom(entityType.ClrType))
            {
                modelBuilder.Entity(entityType.ClrType)
                    .Property(nameof(AggregateRoot.RowVersion))
                    .IsRowVersion();
            }
        }

        base.OnModelCreating(modelBuilder);
    }

    private void ConfigureTenantFilter<TEntity>(ModelBuilder modelBuilder)
        where TEntity : class, ITenantEntity
    {
        modelBuilder.Entity<TEntity>().HasQueryFilter(e => !tenantContext.HasTenant || e.TenantId == tenantContext.TenantId);
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var actor = string.IsNullOrWhiteSpace(currentUser.UserId) ? "system" : currentUser.UserId;
        var tenantId = tenantContext.HasTenant ? tenantContext.TenantId : Guid.Empty;

        foreach (var entry in ChangeTracker.Entries<ITenantEntity>())
        {
            if (entry.State == EntityState.Added && entry.Entity.TenantId == Guid.Empty && tenantId != Guid.Empty)
            {
                entry.Entity.AssignTenant(tenantId);
            }
        }

        foreach (var entry in ChangeTracker.Entries<IAuditableEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.SetCreated(now, actor);
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.SetUpdated(now, actor);
            }
        }

        CaptureAuditOutboxMessages(now, actor, tenantId);
        CaptureDomainEventOutboxMessages(now, tenantId);

        return await base.SaveChangesAsync(cancellationToken);
    }

    private void CaptureAuditOutboxMessages(DateTimeOffset now, string actor, Guid tenantId)
    {
        var auditableEntries = ChangeTracker.Entries()
            .Where(e => e.Entity is IAuditable && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToList();

        foreach (var entry in auditableEntries)
        {
            var entityId = entry.Properties.FirstOrDefault(p => p.Metadata.Name == "Id")?.CurrentValue?.ToString() ?? string.Empty;
            var before = entry.State == EntityState.Added ? null : SerializeValues(entry, useOriginal: true);
            var after = entry.State == EntityState.Deleted ? null : SerializeValues(entry, useOriginal: false);

            var effectiveTenant = entry.Entity is ITenantEntity te && te.TenantId != Guid.Empty ? te.TenantId : tenantId;
            var evt = new AuditEventRecorded(
                effectiveTenant,
                actor,
                Schema,
                entry.Metadata.ClrType.Name,
                entityId,
                entry.State.ToString(),
                before,
                after);

            OutboxMessages.Add(new OutboxMessage
            {
                TenantId = effectiveTenant,
                Topic = $"erp.{Schema}.audit-event-recorded",
                EventType = typeof(AuditEventRecorded).AssemblyQualifiedName ?? typeof(AuditEventRecorded).FullName!,
                PayloadJson = JsonSerializer.Serialize(evt, AuditJsonOptions),
                OccurredAt = now
            });
        }
    }

    private void CaptureDomainEventOutboxMessages(DateTimeOffset now, Guid tenantId)
    {
        var entitiesWithEvents = ChangeTracker.Entries<Entity>()
            .Where(e => e.Entity.DomainEvents.Count > 0)
            .Select(e => e.Entity)
            .ToList();

        foreach (var entity in entitiesWithEvents)
        {
            var effectiveTenant = entity is ITenantEntity te && te.TenantId != Guid.Empty ? te.TenantId : tenantId;
            foreach (var domainEvent in entity.DomainEvents)
            {
                if (domainEvent is IIntegrationEvent integrationEvent)
                {
                    OutboxMessages.Add(new OutboxMessage
                    {
                        TenantId = effectiveTenant,
                        Topic = $"erp.{integrationEvent.Module}.{integrationEvent.EventName}",
                        EventType = integrationEvent.GetType().AssemblyQualifiedName ?? integrationEvent.GetType().FullName!,
                        PayloadJson = JsonSerializer.Serialize(integrationEvent, integrationEvent.GetType(), AuditJsonOptions),
                        OccurredAt = now
                    });
                }
            }

            entity.ClearDomainEvents();
        }
    }

    private static string SerializeValues(EntityEntry entry, bool useOriginal)
    {
        var dict = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var prop in entry.Properties)
        {
            if (prop.Metadata.Name is "RowVersion")
            {
                continue;
            }

            dict[prop.Metadata.Name] = useOriginal ? prop.OriginalValue : prop.CurrentValue;
        }

        return JsonSerializer.Serialize(dict, AuditJsonOptions);
    }
}
