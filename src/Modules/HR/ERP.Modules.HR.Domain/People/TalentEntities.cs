using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.HR.Domain.People;

public sealed class PerformanceReview : AggregateRoot, IAuditable
{
    private PerformanceReview() { }

    public Guid EmployeeId { get; private set; }
    public string ReviewPeriod { get; private set; } = string.Empty;
    public string ReviewerName { get; private set; } = string.Empty;
    public decimal Rating { get; private set; }
    public string GoalsSummary { get; private set; } = string.Empty;
    public string? Feedback { get; private set; }

    public static Result<PerformanceReview> Create(
        Guid tenantId, Guid employeeId, string reviewPeriod, string reviewerName, decimal rating, string goalsSummary, string? feedback)
    {
        if (employeeId == Guid.Empty) return Error.Validation("hr.perf.employee_required", "Employee is required.");
        if (string.IsNullOrWhiteSpace(reviewPeriod)) return Error.Validation("hr.perf.period_required", "Review period is required.");
        if (rating < 1m || rating > 5m) return Error.Validation("hr.perf.rating_invalid", "Rating must be between 1.0 and 5.0.");

        var entity = new PerformanceReview
        {
            EmployeeId = employeeId,
            ReviewPeriod = reviewPeriod.Trim(),
            ReviewerName = string.IsNullOrWhiteSpace(reviewerName) ? "Manager" : reviewerName.Trim(),
            Rating = decimal.Round(rating, 2, MidpointRounding.AwayFromZero),
            GoalsSummary = goalsSummary.Trim(),
            Feedback = feedback?.Trim()
        };
        entity.AssignTenant(tenantId);
        return entity;
    }
}

public enum TrainingStatus { Enrolled = 1, Completed = 2 }

public sealed class TrainingEnrollment : AggregateRoot, IAuditable
{
    private TrainingEnrollment() { }

    public Guid EmployeeId { get; private set; }
    public string CourseName { get; private set; } = string.Empty;
    public string Provider { get; private set; } = string.Empty;
    public DateOnly? CompletedOn { get; private set; }
    public TrainingStatus Status { get; private set; } = TrainingStatus.Enrolled;

    public static Result<TrainingEnrollment> Create(Guid tenantId, Guid employeeId, string courseName, string provider)
    {
        if (employeeId == Guid.Empty) return Error.Validation("hr.training.employee_required", "Employee is required.");
        if (string.IsNullOrWhiteSpace(courseName)) return Error.Validation("hr.training.course_required", "Course name is required.");

        var entity = new TrainingEnrollment
        {
            EmployeeId = employeeId,
            CourseName = courseName.Trim(),
            Provider = string.IsNullOrWhiteSpace(provider) ? "Internal" : provider.Trim(),
            Status = TrainingStatus.Enrolled
        };
        entity.AssignTenant(tenantId);
        return entity;
    }

    public Result Complete(DateOnly date)
    {
        Status = TrainingStatus.Completed;
        CompletedOn = date;
        return Result.Success();
    }
}

public sealed class BenefitEnrollment : AggregateRoot, IAuditable
{
    private BenefitEnrollment() { }

    public Guid EmployeeId { get; private set; }
    public string PlanName { get; private set; } = string.Empty;
    public decimal EmployerContribution { get; private set; }
    public decimal EmployeeContribution { get; private set; }
    public DateOnly EffectiveDate { get; private set; }
    public bool IsActive { get; private set; } = true;

    public static Result<BenefitEnrollment> Create(
        Guid tenantId, Guid employeeId, string planName, decimal employerContribution, decimal employeeContribution, DateOnly effectiveDate)
    {
        if (employeeId == Guid.Empty) return Error.Validation("hr.benefit.employee_required", "Employee is required.");
        if (string.IsNullOrWhiteSpace(planName)) return Error.Validation("hr.benefit.plan_required", "Plan name is required.");
        if (employerContribution < 0m || employeeContribution < 0m) return Error.Validation("hr.benefit.amount_invalid", "Contributions cannot be negative.");

        var entity = new BenefitEnrollment
        {
            EmployeeId = employeeId,
            PlanName = planName.Trim(),
            EmployerContribution = decimal.Round(employerContribution, 2, MidpointRounding.AwayFromZero),
            EmployeeContribution = decimal.Round(employeeContribution, 2, MidpointRounding.AwayFromZero),
            EffectiveDate = effectiveDate,
            IsActive = true
        };
        entity.AssignTenant(tenantId);
        return entity;
    }
}
