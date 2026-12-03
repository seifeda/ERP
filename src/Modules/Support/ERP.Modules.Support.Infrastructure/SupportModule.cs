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
        Navigation: [new("Ticket inbox", "/support/tickets", SupportPermissions.TicketsRead)]);

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<SupportDbContext>(configuration, "support");
        services.AddScoped<ISupportDbContext>(sp => sp.GetRequiredService<SupportDbContext>());
        services.AddValidatorsFromAssemblyContaining<CreateTicketValidator>();
        services.AddScoped<IRequestHandler<CreateTicketCommand, Result<TicketDto>>, CreateTicketHandler>();
        services.AddScoped<IRequestHandler<EscalateTicketCommand, Result>, EscalateTicketHandler>();
        services.AddScoped<IRequestHandler<ResolveTicketCommand, Result>, ResolveTicketHandler>();
        services.AddScoped<IRequestHandler<GetTicketsQuery, Result<IReadOnlyList<TicketDto>>>, GetTicketsHandler>();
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
    }
}
