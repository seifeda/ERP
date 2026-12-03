using ERP.BuildingBlocks;
using ERP.BuildingBlocks.Modules;
using ERP.BuildingBlocks.Persistence;
using ERP.BuildingBlocks.Web;
using ERP.Modules.Integrations.Contracts;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Modules;
using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.Modules.Integrations.Infrastructure;

public sealed class IntegrationAuditLog : AggregateRoot
{
    private IntegrationAuditLog() { }
    public string Provider { get; private set; } = string.Empty;
    public string MessageType { get; private set; } = string.Empty;
    public string IdempotencyKey { get; private set; } = string.Empty;
    public string Status { get; private set; } = "Accepted";
    public DateTimeOffset OccurredAt { get; private set; }

    public static IntegrationAuditLog Record(Guid tenantId, string provider, string messageType, string idempotencyKey, string status, DateTimeOffset at)
    {
        var log = new IntegrationAuditLog { Provider = provider, MessageType = messageType, IdempotencyKey = idempotencyKey, Status = status, OccurredAt = at };
        log.AssignTenant(tenantId);
        return log;
    }
}

public sealed class IntegrationsDbContext(
    DbContextOptions<IntegrationsDbContext> options,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ModuleDbContext(options, tenantContext, currentUser, clock)
{
    protected override string Schema => "integrations";
    public DbSet<IntegrationAuditLog> AuditLogs => Set<IntegrationAuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<IntegrationAuditLog>(b =>
        {
            b.ToTable("audit_logs");
            b.HasKey(x => x.Id);
            b.Property(x => x.Provider).HasMaxLength(64).IsRequired();
            b.Property(x => x.MessageType).HasMaxLength(64).IsRequired();
            b.Property(x => x.IdempotencyKey).HasMaxLength(120).IsRequired();
            b.Property(x => x.Status).HasMaxLength(32).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.IdempotencyKey }).IsUnique();
        });
    }
}

public sealed record DispatchPain001Command(string BankCode, string BatchReference, decimal TotalAmount, string Currency) : ICommand<Guid>;
public sealed class DispatchPain001Handler(IntegrationsDbContext db, ITenantContext tenantContext, IDateTimeProvider clock)
    : IRequestHandler<DispatchPain001Command, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(DispatchPain001Command request, CancellationToken ct)
    {
        var key = $"pain001:{request.BankCode}:{request.BatchReference}".ToUpperInvariant();
        var existing = await db.AuditLogs.FirstOrDefaultAsync(x => x.IdempotencyKey == key, ct);
        if (existing is not null) return existing.Id;

        var log = IntegrationAuditLog.Record(tenantContext.TenantId, request.BankCode, "ISO20022.pain.001", key, "Dispatched", clock.UtcNow);
        db.AuditLogs.Add(log);
        await db.SaveChangesAsync(ct);
        return log.Id;
    }
}

public sealed class IntegrationsModule : IModule
{
    public ModuleDescriptor Descriptor { get; } = new(
        Name: "Integrations ACL",
        Schema: "integrations",
        BasePath: "/integrations",
        Icon: "layers",
        Order: 95,
        Navigation: []);

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<IntegrationsDbContext>(configuration, "integrations");
        services.AddScoped<IRequestHandler<DispatchPain001Command, Result<Guid>>, DispatchPain001Handler>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/integrations").WithTags("Integrations");
        group.MapPost("/banking/pain001", async (DispatchPain001Command cmd, ISender sender, CancellationToken ct) =>
            (await sender.Send(cmd, ct)).ToHttpResult())
            .RequirePermission(IntegrationsPermissions.BankingDispatch);
        group.MapGet("/logs", async (IntegrationsDbContext db, CancellationToken ct) =>
            TypedResults.Ok(await db.AuditLogs.AsNoTracking().OrderByDescending(x => x.OccurredAt).Take(100).ToListAsync(ct)))
            .RequirePermission(IntegrationsPermissions.LogsRead);
    }
}
