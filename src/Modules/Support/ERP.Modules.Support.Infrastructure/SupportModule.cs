using ERP.BuildingBlocks;
using ERP.BuildingBlocks.Modules;
using ERP.BuildingBlocks.Persistence;
using ERP.BuildingBlocks.Web;
using ERP.Modules.Support.Application.Tickets;
using ERP.Modules.Support.Contracts;
using ERP.Modules.Support.Domain.Tickets;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Modules;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.Modules.Support.Infrastructure;

public sealed class SupportDbContext(
    DbContextOptions<SupportDbContext> options,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ModuleDbContext(options, tenantContext, currentUser, clock), ISupportDbContext
{
    protected override string Schema => "support";
    public DbSet<SupportTicket> Tickets => Set<SupportTicket>();
    public DbSet<KnowledgeArticle> KnowledgeArticles => Set<KnowledgeArticle>();
    public DbSet<WarrantyRecord> WarrantyRecords => Set<WarrantyRecord>();
    public DbSet<FieldServiceDispatch> FieldServiceDispatches => Set<FieldServiceDispatch>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<SupportTicket>(b =>
        {
            b.ToTable("tickets");
            b.HasKey(x => x.Id);
            b.Property(x => x.TicketNumber).HasMaxLength(40).IsRequired();
            b.Property(x => x.CustomerName).HasMaxLength(200).IsRequired();
            b.Property(x => x.Subject).HasMaxLength(300).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.TicketNumber }).IsUnique();
        });
        modelBuilder.Entity<KnowledgeArticle>(b =>
        {
            b.ToTable("knowledge_articles"); b.HasKey(x => x.Id);
            b.Property(x => x.Code).HasMaxLength(32).IsRequired();
            b.Property(x => x.Title).HasMaxLength(200).IsRequired();
            b.Property(x => x.Category).HasMaxLength(80).IsRequired();
            b.Property(x => x.Body).HasMaxLength(4000).IsRequired();
        });
        modelBuilder.Entity<WarrantyRecord>(b =>
        {
            b.ToTable("warranties"); b.HasKey(x => x.Id);
            b.Property(x => x.SerialNumber).HasMaxLength(100).IsRequired();
            b.Property(x => x.CustomerName).HasMaxLength(200).IsRequired();
            b.Property(x => x.ProductName).HasMaxLength(200).IsRequired();
        });
        modelBuilder.Entity<FieldServiceDispatch>(b =>
        {
            b.ToTable("field_service_dispatches"); b.HasKey(x => x.Id);
            b.Property(x => x.DispatchNumber).HasMaxLength(40).IsRequired();
            b.Property(x => x.CustomerName).HasMaxLength(200).IsRequired();
            b.Property(x => x.TechnicianName).HasMaxLength(150).IsRequired();
            b.Property(x => x.SiteAddress).HasMaxLength(300);
        });
    }
}

public sealed class SupportModule : IModule
{
    public ModuleDescriptor Descriptor { get; } = new(
        Name: "Support",
        Schema: "support",
        BasePath: "/support",
        Icon: "alert",
        Order: 87,
        Navigation:
        [
            new("Ticket inbox", "/support/tickets", SupportPermissions.TicketsRead),
            new("KB, warranties & field service", "/support/service", SupportPermissions.TicketsRead)
        ]);

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<SupportDbContext>(configuration, "support");
        services.AddScoped<ISupportDbContext>(sp => sp.GetRequiredService<SupportDbContext>());
        services.AddValidatorsFromAssemblyContaining<CreateTicketValidator>();
        services.AddScoped<IRequestHandler<CreateTicketCommand, Result<TicketDto>>, CreateTicketHandler>();
        services.AddScoped<IRequestHandler<EscalateTicketCommand, Result>, EscalateTicketHandler>();
        services.AddScoped<IRequestHandler<ResolveTicketCommand, Result>, ResolveTicketHandler>();
        services.AddScoped<IRequestHandler<GetTicketsQuery, Result<IReadOnlyList<TicketDto>>>, GetTicketsHandler>();
        services.AddScoped<IRequestHandler<CreateKnowledgeArticleCommand, Result<KnowledgeArticleDto>>, CreateKnowledgeArticleHandler>();
        services.AddScoped<IRequestHandler<GetKnowledgeArticlesQuery, Result<IReadOnlyList<KnowledgeArticleDto>>>, GetKnowledgeArticlesHandler>();
        services.AddScoped<IRequestHandler<RegisterWarrantyCommand, Result<WarrantyDto>>, RegisterWarrantyHandler>();
        services.AddScoped<IRequestHandler<GetWarrantiesQuery, Result<IReadOnlyList<WarrantyDto>>>, GetWarrantiesHandler>();
        services.AddScoped<IRequestHandler<ScheduleFieldServiceCommand, Result<FieldServiceDispatchDto>>, ScheduleFieldServiceHandler>();
        services.AddScoped<IRequestHandler<CompleteFieldServiceCommand, Result>, CompleteFieldServiceHandler>();
        services.AddScoped<IRequestHandler<GetFieldServiceDispatchesQuery, Result<IReadOnlyList<FieldServiceDispatchDto>>>, GetFieldServiceDispatchesHandler>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/support").WithTags("Support");
        group.MapGet("/tickets", async (ISender sender, CancellationToken ct) => (await sender.Send(new GetTicketsQuery(), ct)).ToHttpResult())
            .RequirePermission(SupportPermissions.TicketsRead);
        group.MapPost("/tickets", async (CreateTicketCommand cmd, ISender sender, CancellationToken ct) => (await sender.Send(cmd, ct)).ToCreatedHttpResult(d => $"/api/v1/support/tickets/{d.Id}"))
            .RequirePermission(SupportPermissions.TicketsWrite);
        group.MapPost("/tickets/{id:guid}/escalate", async (Guid id, ISender sender, CancellationToken ct) => (await sender.Send(new EscalateTicketCommand(id), ct)).ToHttpResult())
            .RequirePermission(SupportPermissions.TicketsWrite);
        group.MapPost("/tickets/{id:guid}/resolve", async (Guid id, ISender sender, CancellationToken ct) => (await sender.Send(new ResolveTicketCommand(id), ct)).ToHttpResult())
            .RequirePermission(SupportPermissions.TicketsWrite);

        group.MapGet("/kb", async (string? search, ISender sender, CancellationToken ct) => (await sender.Send(new GetKnowledgeArticlesQuery(search), ct)).ToHttpResult())
            .RequirePermission(SupportPermissions.TicketsRead);
        group.MapPost("/kb", async (CreateKnowledgeArticleCommand cmd, ISender sender, CancellationToken ct) => (await sender.Send(cmd, ct)).ToCreatedHttpResult(d => $"/api/v1/support/kb/{d.Id}"))
            .RequirePermission(SupportPermissions.TicketsWrite);
        group.MapGet("/warranties", async (ISender sender, CancellationToken ct) => (await sender.Send(new GetWarrantiesQuery(), ct)).ToHttpResult())
            .RequirePermission(SupportPermissions.TicketsRead);
        group.MapPost("/warranties", async (RegisterWarrantyCommand cmd, ISender sender, CancellationToken ct) => (await sender.Send(cmd, ct)).ToCreatedHttpResult(d => $"/api/v1/support/warranties/{d.Id}"))
            .RequirePermission(SupportPermissions.TicketsWrite);
        group.MapGet("/dispatch", async (ISender sender, CancellationToken ct) => (await sender.Send(new GetFieldServiceDispatchesQuery(), ct)).ToHttpResult())
            .RequirePermission(SupportPermissions.TicketsRead);
        group.MapPost("/dispatch", async (ScheduleFieldServiceCommand cmd, ISender sender, CancellationToken ct) => (await sender.Send(cmd, ct)).ToCreatedHttpResult(d => $"/api/v1/support/dispatch/{d.Id}"))
            .RequirePermission(SupportPermissions.TicketsWrite);
        group.MapPost("/dispatch/{id:guid}/complete", async (Guid id, ISender sender, CancellationToken ct) => (await sender.Send(new CompleteFieldServiceCommand(id), ct)).ToHttpResult())
            .RequirePermission(SupportPermissions.TicketsWrite);
    }
}
