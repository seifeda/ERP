using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Projects.Domain.Wbs;

public enum ProjectTaskStatus { Todo = 1, InProgress = 2, Done = 3 }

public sealed class ProjectTask : AggregateRoot, IAuditable
{
    private ProjectTask() { }

    public Guid ProjectId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string AssigneeName { get; private set; } = string.Empty;
    public decimal PlannedHours { get; private set; }
    public ProjectTaskStatus Status { get; private set; } = ProjectTaskStatus.Todo;

    public static Result<ProjectTask> Create(Guid tenantId, Guid projectId, string title, string assigneeName, decimal plannedHours)
    {
        if (projectId == Guid.Empty) return Error.Validation("projects.task.project_required", "Project is required.");
        if (string.IsNullOrWhiteSpace(title)) return Error.Validation("projects.task.title_required", "Task title is required.");
        if (plannedHours < 0m) return Error.Validation("projects.task.hours_invalid", "Planned hours cannot be negative.");

        var entity = new ProjectTask
        {
            ProjectId = projectId,
            Title = title.Trim(),
            AssigneeName = string.IsNullOrWhiteSpace(assigneeName) ? "Unassigned" : assigneeName.Trim(),
            PlannedHours = decimal.Round(plannedHours, 2, MidpointRounding.AwayFromZero),
            Status = ProjectTaskStatus.Todo
        };
        entity.AssignTenant(tenantId);
        return entity;
    }

    public void Complete() => Status = ProjectTaskStatus.Done;
}

public sealed class ProjectTimeEntry : AggregateRoot, IAuditable
{
    private ProjectTimeEntry() { }

    public Guid ProjectId { get; private set; }
    public Guid? TaskId { get; private set; }
    public string ResourceName { get; private set; } = string.Empty;
    public DateOnly WorkDate { get; private set; }
    public decimal Hours { get; private set; }
    public decimal HourlyRate { get; private set; }
    public bool IsBillable { get; private set; } = true;
    public bool IsBilled { get; private set; }
    public decimal Amount => decimal.Round(Hours * HourlyRate, 2, MidpointRounding.AwayFromZero);

    public static Result<ProjectTimeEntry> Create(
        Guid tenantId, Guid projectId, Guid? taskId, string resourceName, DateOnly workDate, decimal hours, decimal hourlyRate, bool isBillable)
    {
        if (projectId == Guid.Empty) return Error.Validation("projects.time.project_required", "Project is required.");
        if (string.IsNullOrWhiteSpace(resourceName)) return Error.Validation("projects.time.resource_required", "Resource name is required.");
        if (hours <= 0m) return Error.Validation("projects.time.hours_invalid", "Hours must be positive.");
        if (hourlyRate < 0m) return Error.Validation("projects.time.rate_invalid", "Hourly rate cannot be negative.");

        var entity = new ProjectTimeEntry
        {
            ProjectId = projectId,
            TaskId = taskId,
            ResourceName = resourceName.Trim(),
            WorkDate = workDate,
            Hours = decimal.Round(hours, 2, MidpointRounding.AwayFromZero),
            HourlyRate = decimal.Round(hourlyRate, 2, MidpointRounding.AwayFromZero),
            IsBillable = isBillable,
            IsBilled = false
        };
        entity.AssignTenant(tenantId);
        return entity;
    }

    public void MarkBilled() => IsBilled = true;
}
