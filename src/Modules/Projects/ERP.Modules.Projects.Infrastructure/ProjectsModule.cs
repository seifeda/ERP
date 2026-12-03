using ERP.BuildingBlocks;
using ERP.BuildingBlocks.Modules;
using ERP.BuildingBlocks.Persistence;
using ERP.BuildingBlocks.Web;
using ERP.Modules.Projects.Application.Wbs;
using ERP.Modules.Projects.Contracts;
using ERP.Modules.Projects.Domain.Wbs;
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

namespace ERP.Modules.Projects.Infrastructure;

public sealed class ProjectsDbContext(
    DbContextOptions<ProjectsDbContext> options,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ModuleDbContext(options, tenantContext, currentUser, clock), IProjectsDbContext
{
    protected override string Schema => "projects";
    public DbSet<Project> Projects => Set<Project>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<Project>(b =>
        {
            b.ToTable("projects");
            b.HasKey(x => x.Id);
            b.Property(x => x.Code).HasMaxLength(32).IsRequired();
            b.Property(x => x.Name).HasMaxLength(200).IsRequired();
            b.Property(x => x.Budget).HasPrecision(19, 4);
            b.Property(x => x.ActualCost).HasPrecision(19, 4);
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            b.HasMany(x => x.Milestones).WithOne().HasForeignKey(m => m.ProjectId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(x => x.Milestones).UsePropertyAccessMode(PropertyAccessMode.Field);
        });
        modelBuilder.Entity<ProjectMilestone>(b =>
        {
            b.ToTable("milestones");
            b.HasKey(x => x.Id);
            b.Property(x => x.Name).HasMaxLength(200).IsRequired();
            b.Property(x => x.BillingAmount).HasPrecision(19, 4);
        });
    }
}

public sealed class ProjectsModule : IModule
{
    public ModuleDescriptor Descriptor { get; } = new(
        Name: "Projects",
        Schema: "projects",
        BasePath: "/projects",
        Icon: "layers",
        Order: 85,
        Navigation: [new("Projects & milestones", "/projects", ProjectsPermissions.ProjectsRead)]);

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<ProjectsDbContext>(configuration, "projects");
        services.AddScoped<IProjectsDbContext>(sp => sp.GetRequiredService<ProjectsDbContext>());
        services.AddValidatorsFromAssemblyContaining<CreateProjectValidator>();
        services.AddScoped<IRequestHandler<CreateProjectCommand, Result<ProjectDto>>, CreateProjectHandler>();
        services.AddScoped<IRequestHandler<CompleteMilestoneCommand, Result>, CompleteMilestoneHandler>();
        services.AddScoped<IRequestHandler<GetProjectsQuery, Result<IReadOnlyList<ProjectDto>>>, GetProjectsHandler>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/projects").WithTags("Projects");
        group.MapGet("/", async (ISender sender, CancellationToken ct) => (await sender.Send(new GetProjectsQuery(), ct)).ToHttpResult())
            .RequirePermission(ProjectsPermissions.ProjectsRead);
        group.MapPost("/", async (CreateProjectCommand cmd, ISender sender, CancellationToken ct) => (await sender.Send(cmd, ct)).ToCreatedHttpResult(d => $"/api/v1/projects/{d.Id}"))
            .RequirePermission(ProjectsPermissions.ProjectsWrite);
        group.MapPost("/{projectId:guid}/milestones/{milestoneId:guid}/complete", async (Guid projectId, Guid milestoneId, ISender sender, CancellationToken ct) =>
            (await sender.Send(new CompleteMilestoneCommand(projectId, milestoneId), ct)).ToHttpResult())
            .RequirePermission(ProjectsPermissions.ProjectsWrite);
    }
}
