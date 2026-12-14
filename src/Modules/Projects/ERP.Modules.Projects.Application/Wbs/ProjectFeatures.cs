using ERP.Modules.Projects.Contracts.Events;
using ERP.Modules.Projects.Domain.Wbs;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Projects.Application.Wbs;

public interface IProjectsDbContext
{
    DbSet<Project> Projects { get; }
    DbSet<ProjectTask> ProjectTasks { get; }
    DbSet<ProjectTimeEntry> ProjectTimeEntries { get; }
    void StageIntegrationEvent(IIntegrationEvent integrationEvent);
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public sealed record MilestoneDto(Guid Id, string Name, decimal BillingAmount, bool IsCompleted);
public sealed record ProjectDto(Guid Id, string Code, string Name, decimal Budget, decimal ActualCost, ProjectStatus Status, IReadOnlyList<MilestoneDto> Milestones);

public sealed record CreateProjectCommand(string Code, string Name, decimal Budget, string? InitialMilestoneName = null, decimal InitialMilestoneAmount = 0m) : ICommand<ProjectDto>;
public sealed class CreateProjectValidator : AbstractValidator<CreateProjectCommand>
{
    public CreateProjectValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(32);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Budget).GreaterThanOrEqualTo(0);
    }
}

public sealed class CreateProjectHandler(IProjectsDbContext db, ITenantContext tenantContext)
    : IRequestHandler<CreateProjectCommand, Result<ProjectDto>>
{
    public async Task<Result<ProjectDto>> Handle(CreateProjectCommand request, CancellationToken ct)
    {
        var res = Project.Create(tenantContext.TenantId, request.Code, request.Name, request.Budget);
        if (res.IsFailure) return res.Error;

        var p = res.Value;
        if (!string.IsNullOrWhiteSpace(request.InitialMilestoneName))
            p.AddMilestone(request.InitialMilestoneName, request.InitialMilestoneAmount);

        db.Projects.Add(p);
        await db.SaveChangesAsync(ct);
        return ToDto(p);
    }

    internal static ProjectDto ToDto(Project p) => new(
        p.Id, p.Code, p.Name, p.Budget, p.ActualCost, p.Status,
        p.Milestones.Select(m => new MilestoneDto(m.Id, m.Name, m.BillingAmount, m.IsCompleted)).ToList());
}

public sealed record CompleteMilestoneCommand(Guid ProjectId, Guid MilestoneId) : ICommand;
public sealed class CompleteMilestoneHandler(IProjectsDbContext db, ITenantContext tenantContext)
    : IRequestHandler<CompleteMilestoneCommand, Result>
{
    public async Task<Result> Handle(CompleteMilestoneCommand request, CancellationToken ct)
    {
        var p = await db.Projects.Include(x => x.Milestones).FirstOrDefaultAsync(x => x.Id == request.ProjectId, ct);
        if (p is null) return Error.NotFound("projects.project.not_found", "Project not found.");

        var res = p.CompleteMilestone(request.MilestoneId);
        if (res.IsFailure) return res;

        var m = p.Milestones.First(x => x.Id == request.MilestoneId);
        db.StageIntegrationEvent(new MilestoneCompleted(tenantContext.TenantId, p.Id, m.Id, m.Name, m.BillingAmount));
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record GetProjectsQuery : IQuery<IReadOnlyList<ProjectDto>>;
public sealed class GetProjectsHandler(IProjectsDbContext db) : IRequestHandler<GetProjectsQuery, Result<IReadOnlyList<ProjectDto>>>
{
    public async Task<Result<IReadOnlyList<ProjectDto>>> Handle(GetProjectsQuery request, CancellationToken ct)
    {
        var list = await db.Projects.AsNoTracking().Include(p => p.Milestones).OrderBy(p => p.Code).ToListAsync(ct);
        return list.Select(CreateProjectHandler.ToDto).ToList();
    }
}
