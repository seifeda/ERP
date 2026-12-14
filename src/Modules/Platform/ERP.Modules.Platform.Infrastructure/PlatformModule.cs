using ERP.BuildingBlocks;
using ERP.BuildingBlocks.Modules;
using ERP.BuildingBlocks.Persistence;
using ERP.BuildingBlocks.Web;
using ERP.Modules.Platform.Application.Automation;
using ERP.Modules.Platform.Infrastructure.Automation;
using ERP.Modules.Platform.Contracts;
using ERP.Modules.Platform.Domain.Automation;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Modules;
using ERP.SharedKernel.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.Modules.Platform.Infrastructure;

public sealed class PlatformDbContext(
    DbContextOptions<PlatformDbContext> options,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ModuleDbContext(options, tenantContext, currentUser, clock), IPlatformDbContext
{
    protected override string Schema => "platform";
    public DbSet<WorkflowDefinition> Workflows => Set<WorkflowDefinition>();
    public DbSet<WebhookSubscription> Webhooks => Set<WebhookSubscription>();
    public DbSet<WorkflowExecution> WorkflowExecutions => Set<WorkflowExecution>();
    public DbSet<WebhookDelivery> WebhookDeliveries => Set<WebhookDelivery>();
    public DbSet<DocumentAttachment> DocumentAttachments => Set<DocumentAttachment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<WorkflowDefinition>(b =>
        {
            b.ToTable("workflow_definitions");
            b.HasKey(x => x.Id);
            b.Property(x => x.Name).HasMaxLength(150).IsRequired();
            b.Property(x => x.TriggerEvent).HasMaxLength(150).IsRequired();
            b.Property(x => x.ActionSummary).HasMaxLength(300).IsRequired();
        });
        modelBuilder.Entity<WebhookSubscription>(b =>
        {
            b.ToTable("webhook_subscriptions");
            b.HasKey(x => x.Id);
            b.Property(x => x.EventType).HasMaxLength(150).IsRequired();
            b.Property(x => x.TargetUrl).HasMaxLength(500).IsRequired();
        });
        modelBuilder.Entity<WorkflowExecution>(b =>
        {
            b.ToTable("workflow_executions");
            b.HasKey(x => x.Id);
            b.Property(x => x.SourceEvent).HasMaxLength(250).IsRequired();
            b.Property(x => x.TaskTitle).HasMaxLength(300).IsRequired();
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(24);
            b.HasIndex(x => new { x.TenantId, x.WorkflowId, x.SourceEventId }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.Status, x.CreatedAt });
        });
        modelBuilder.Entity<WebhookDelivery>(b =>
        {
            b.ToTable("webhook_deliveries"); b.HasKey(x => x.Id);
            b.Property(x => x.EventType).HasMaxLength(150).IsRequired();
            b.Property(x => x.TargetUrl).HasMaxLength(500).IsRequired();
            b.Property(x => x.PayloadJson).HasMaxLength(4000);
            b.Property(x => x.HmacSignature).HasMaxLength(128).IsRequired();
            b.Property(x => x.Status).HasMaxLength(32).IsRequired();
        });
        modelBuilder.Entity<DocumentAttachment>(b =>
        {
            b.ToTable("document_attachments"); b.HasKey(x => x.Id);
            b.Property(x => x.Module).HasMaxLength(64).IsRequired();
            b.Property(x => x.FileName).HasMaxLength(260).IsRequired();
            b.Property(x => x.ContentType).HasMaxLength(120).IsRequired();
            b.Property(x => x.StorageKey).HasMaxLength(500).IsRequired();
        });
    }
}

public sealed class PlatformModule : IModule
{
    public ModuleDescriptor Descriptor { get; } = new(
        Name: "Platform & AI",
        Schema: "platform",
        BasePath: "/platform",
        Icon: "layers",
        Order: 89,
        Navigation: [new("Workflows & webhooks", "/platform/automation", PlatformPermissions.WorkflowsRead)]);

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<PlatformDbContext>(configuration, "platform");
        services.AddScoped<IPlatformDbContext>(sp => sp.GetRequiredService<PlatformDbContext>());
        services.AddScoped<IIntegrationEventObserver, WorkflowEventObserver>();
        services.AddScoped<IRequestHandler<CreateWorkflowCommand, Result<WorkflowDto>>, CreateWorkflowHandler>();
        services.AddScoped<IRequestHandler<GetWorkflowsQuery, Result<IReadOnlyList<WorkflowDto>>>, GetWorkflowsHandler>();
        services.AddScoped<IRequestHandler<GetWorkflowExecutionsQuery, Result<IReadOnlyList<WorkflowExecutionDto>>>, GetWorkflowExecutionsHandler>();
        services.AddScoped<IRequestHandler<CompleteWorkflowExecutionCommand, Result>, CompleteWorkflowExecutionHandler>();
        services.AddScoped<IRequestHandler<CreateWebhookCommand, Result<WebhookDto>>, CreateWebhookHandler>();
        services.AddScoped<IRequestHandler<GetWebhooksQuery, Result<IReadOnlyList<WebhookDto>>>, GetWebhooksHandler>();
        services.AddScoped<IRequestHandler<DispatchSignedWebhookCommand, Result<WebhookDeliveryDto>>, DispatchSignedWebhookHandler>();
        services.AddScoped<IRequestHandler<GetWebhookDeliveriesQuery, Result<IReadOnlyList<WebhookDeliveryDto>>>, GetWebhookDeliveriesHandler>();
        services.AddScoped<IRequestHandler<RegisterAttachmentCommand, Result<DocumentAttachmentDto>>, RegisterAttachmentHandler>();
        services.AddScoped<IRequestHandler<GetAttachmentsQuery, Result<IReadOnlyList<DocumentAttachmentDto>>>, GetAttachmentsHandler>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/platform").WithTags("Platform");
        group.MapGet("/workflows", async (ISender sender, CancellationToken ct) => (await sender.Send(new GetWorkflowsQuery(), ct)).ToHttpResult())
            .RequirePermission(PlatformPermissions.WorkflowsRead);
        group.MapPost("/workflows", async (CreateWorkflowCommand cmd, ISender sender, CancellationToken ct) => (await sender.Send(cmd, ct)).ToCreatedHttpResult(d => $"/api/v1/platform/workflows/{d.Id}"))
            .RequirePermission(PlatformPermissions.WorkflowsWrite);
        group.MapGet("/workflow-executions", async (ISender sender, CancellationToken ct) => (await sender.Send(new GetWorkflowExecutionsQuery(), ct)).ToHttpResult())
            .RequirePermission(PlatformPermissions.WorkflowsRead);
        group.MapPost("/workflow-executions/{id:guid}/complete", async (Guid id, ISender sender, CancellationToken ct) => (await sender.Send(new CompleteWorkflowExecutionCommand(id), ct)).ToHttpResult())
            .RequirePermission(PlatformPermissions.WorkflowsWrite);
        group.MapGet("/webhooks", async (ISender sender, CancellationToken ct) => (await sender.Send(new GetWebhooksQuery(), ct)).ToHttpResult())
            .RequirePermission(PlatformPermissions.WorkflowsRead);
        group.MapPost("/webhooks", async (CreateWebhookCommand cmd, ISender sender, CancellationToken ct) => (await sender.Send(cmd, ct)).ToCreatedHttpResult(d => $"/api/v1/platform/webhooks/{d.Id}"))
            .RequirePermission(PlatformPermissions.WorkflowsWrite);
        group.MapPost("/webhooks/{id:guid}/dispatch-test", async (Guid id, DispatchWebhookTestRequest body, ISender sender, CancellationToken ct) =>
            (await sender.Send(new DispatchSignedWebhookCommand(id, body.PayloadJson, body.SigningSecret ?? "erp-dev-secret"), ct)).ToHttpResult())
            .RequirePermission(PlatformPermissions.WorkflowsWrite);
        group.MapGet("/webhooks/deliveries", async (ISender sender, CancellationToken ct) => (await sender.Send(new GetWebhookDeliveriesQuery(), ct)).ToHttpResult())
            .RequirePermission(PlatformPermissions.WorkflowsRead);
        group.MapGet("/attachments", async (string? module, Guid? entityId, ISender sender, CancellationToken ct) => (await sender.Send(new GetAttachmentsQuery(module, entityId), ct)).ToHttpResult())
            .RequirePermission(PlatformPermissions.WorkflowsRead);
        group.MapPost("/attachments", async (RegisterAttachmentCommand cmd, ISender sender, CancellationToken ct) => (await sender.Send(cmd, ct)).ToCreatedHttpResult(d => $"/api/v1/platform/attachments/{d.Id}"))
            .RequirePermission(PlatformPermissions.WorkflowsWrite);
    }
}

public sealed record DispatchWebhookTestRequest(string PayloadJson, string? SigningSecret = null);
