using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Projects.Domain.Wbs;

public enum ProjectStatus { Active = 1, Completed = 2, OnHold = 3 }

public sealed class ProjectMilestone : Entity
{
    private ProjectMilestone() { }
    internal ProjectMilestone(Guid projectId, string name, decimal billingAmount)
    {
        ProjectId = projectId;
        Name = name.Trim();
        BillingAmount = decimal.Round(Math.Max(0m, billingAmount), 4);
    }

    public Guid ProjectId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public decimal BillingAmount { get; private set; }
    public bool IsCompleted { get; private set; }

    internal Result Complete()
    {
        if (IsCompleted) return Error.Conflict("projects.milestone.already_completed", "Milestone is already completed.");
        IsCompleted = true;
        return Result.Success();
    }
}

public sealed class Project : AggregateRoot, IAuditable
{
    private readonly List<ProjectMilestone> _milestones = [];
    private Project() { }

    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public decimal Budget { get; private set; }
    public decimal ActualCost { get; private set; }
    public ProjectStatus Status { get; private set; } = ProjectStatus.Active;
    public IReadOnlyCollection<ProjectMilestone> Milestones => _milestones.AsReadOnly();

    public static Result<Project> Create(Guid tenantId, string code, string name, decimal budget)
    {
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name) || budget < 0m)
            return Error.Validation("projects.project.invalid", "Project code, name, and non-negative budget are required.");

        var p = new Project { Code = code.Trim().ToUpperInvariant(), Name = name.Trim(), Budget = decimal.Round(budget, 4), Status = ProjectStatus.Active };
        p.AssignTenant(tenantId);
        return p;
    }

    public ProjectMilestone AddMilestone(string name, decimal billingAmount)
    {
        var m = new ProjectMilestone(Id, name, billingAmount);
        _milestones.Add(m);
        return m;
    }

    public Result CompleteMilestone(Guid milestoneId)
    {
        var m = _milestones.FirstOrDefault(x => x.Id == milestoneId);
        if (m is null) return Error.NotFound("projects.milestone.not_found", "Milestone not found.");
        return m.Complete();
    }
}
