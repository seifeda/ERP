using ERP.Modules.HR.Application.Abstractions;
using ERP.Modules.HR.Domain.People;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.HR.Application.People;

public sealed record PerformanceReviewDto(Guid Id, Guid EmployeeId, string EmployeeName, string ReviewPeriod, string ReviewerName, decimal Rating, string GoalsSummary, string? Feedback);
public sealed record TrainingEnrollmentDto(Guid Id, Guid EmployeeId, string EmployeeName, string CourseName, string Provider, TrainingStatus Status, DateOnly? CompletedOn);
public sealed record BenefitEnrollmentDto(Guid Id, Guid EmployeeId, string EmployeeName, string PlanName, decimal EmployerContribution, decimal EmployeeContribution, DateOnly EffectiveDate, bool IsActive);

public sealed record RecordPerformanceReviewCommand(Guid EmployeeId, string ReviewPeriod, string ReviewerName, decimal Rating, string GoalsSummary, string? Feedback = null) : ICommand<PerformanceReviewDto>;
public sealed class RecordPerformanceReviewHandler(IHrDbContext db, ITenantContext tenantContext)
    : IRequestHandler<RecordPerformanceReviewCommand, Result<PerformanceReviewDto>>
{
    public async Task<Result<PerformanceReviewDto>> Handle(RecordPerformanceReviewCommand request, CancellationToken ct)
    {
        var emp = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == request.EmployeeId, ct);
        if (emp is null) return Error.NotFound("hr.employee.not_found", "Employee not found.");

        var created = PerformanceReview.Create(tenantContext.TenantId, emp.Id, request.ReviewPeriod, request.ReviewerName, request.Rating, request.GoalsSummary, request.Feedback);
        if (created.IsFailure) return created.Error;

        db.PerformanceReviews.Add(created.Value);
        await db.SaveChangesAsync(ct);
        var r = created.Value;
        return new PerformanceReviewDto(r.Id, r.EmployeeId, emp.FullName, r.ReviewPeriod, r.ReviewerName, r.Rating, r.GoalsSummary, r.Feedback);
    }
}

public sealed record GetPerformanceReviewsQuery : IQuery<IReadOnlyList<PerformanceReviewDto>>;
public sealed class GetPerformanceReviewsHandler(IHrDbContext db) : IRequestHandler<GetPerformanceReviewsQuery, Result<IReadOnlyList<PerformanceReviewDto>>>
{
    public async Task<Result<IReadOnlyList<PerformanceReviewDto>>> Handle(GetPerformanceReviewsQuery request, CancellationToken ct)
    {
        var items = await db.PerformanceReviews.AsNoTracking().OrderByDescending(x => x.ReviewPeriod).Take(100).ToListAsync(ct);
        var emps = await db.Employees.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.FullName, ct);
        return items.Select(r => new PerformanceReviewDto(r.Id, r.EmployeeId, emps.GetValueOrDefault(r.EmployeeId, string.Empty), r.ReviewPeriod, r.ReviewerName, r.Rating, r.GoalsSummary, r.Feedback)).ToList();
    }
}

public sealed record EnrollTrainingCommand(Guid EmployeeId, string CourseName, string Provider) : ICommand<TrainingEnrollmentDto>;
public sealed class EnrollTrainingHandler(IHrDbContext db, ITenantContext tenantContext) : IRequestHandler<EnrollTrainingCommand, Result<TrainingEnrollmentDto>>
{
    public async Task<Result<TrainingEnrollmentDto>> Handle(EnrollTrainingCommand request, CancellationToken ct)
    {
        var emp = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == request.EmployeeId, ct);
        if (emp is null) return Error.NotFound("hr.employee.not_found", "Employee not found.");

        var created = TrainingEnrollment.Create(tenantContext.TenantId, emp.Id, request.CourseName, request.Provider);
        if (created.IsFailure) return created.Error;

        db.TrainingEnrollments.Add(created.Value);
        await db.SaveChangesAsync(ct);
        var t = created.Value;
        return new TrainingEnrollmentDto(t.Id, t.EmployeeId, emp.FullName, t.CourseName, t.Provider, t.Status, t.CompletedOn);
    }
}

public sealed record CompleteTrainingCommand(Guid EnrollmentId) : ICommand;
public sealed class CompleteTrainingHandler(IHrDbContext db, IDateTimeProvider clock) : IRequestHandler<CompleteTrainingCommand, Result>
{
    public async Task<Result> Handle(CompleteTrainingCommand request, CancellationToken ct)
    {
        var item = await db.TrainingEnrollments.FirstOrDefaultAsync(x => x.Id == request.EnrollmentId, ct);
        if (item is null) return Error.NotFound("hr.training.not_found", "Training enrollment not found.");
        item.Complete(clock.TodayUtc);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record GetTrainingEnrollmentsQuery : IQuery<IReadOnlyList<TrainingEnrollmentDto>>;
public sealed class GetTrainingEnrollmentsHandler(IHrDbContext db) : IRequestHandler<GetTrainingEnrollmentsQuery, Result<IReadOnlyList<TrainingEnrollmentDto>>>
{
    public async Task<Result<IReadOnlyList<TrainingEnrollmentDto>>> Handle(GetTrainingEnrollmentsQuery request, CancellationToken ct)
    {
        var items = await db.TrainingEnrollments.AsNoTracking().OrderByDescending(x => x.CreatedAt).Take(100).ToListAsync(ct);
        var emps = await db.Employees.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.FullName, ct);
        return items.Select(t => new TrainingEnrollmentDto(t.Id, t.EmployeeId, emps.GetValueOrDefault(t.EmployeeId, string.Empty), t.CourseName, t.Provider, t.Status, t.CompletedOn)).ToList();
    }
}

public sealed record EnrollBenefitCommand(Guid EmployeeId, string PlanName, decimal EmployerContribution, decimal EmployeeContribution, DateOnly EffectiveDate) : ICommand<BenefitEnrollmentDto>;
public sealed class EnrollBenefitHandler(IHrDbContext db, ITenantContext tenantContext) : IRequestHandler<EnrollBenefitCommand, Result<BenefitEnrollmentDto>>
{
    public async Task<Result<BenefitEnrollmentDto>> Handle(EnrollBenefitCommand request, CancellationToken ct)
    {
        var emp = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == request.EmployeeId, ct);
        if (emp is null) return Error.NotFound("hr.employee.not_found", "Employee not found.");

        var created = BenefitEnrollment.Create(tenantContext.TenantId, emp.Id, request.PlanName, request.EmployerContribution, request.EmployeeContribution, request.EffectiveDate);
        if (created.IsFailure) return created.Error;

        db.BenefitEnrollments.Add(created.Value);
        await db.SaveChangesAsync(ct);
        var b = created.Value;
        return new BenefitEnrollmentDto(b.Id, b.EmployeeId, emp.FullName, b.PlanName, b.EmployerContribution, b.EmployeeContribution, b.EffectiveDate, b.IsActive);
    }
}

public sealed record GetBenefitEnrollmentsQuery : IQuery<IReadOnlyList<BenefitEnrollmentDto>>;
public sealed class GetBenefitEnrollmentsHandler(IHrDbContext db) : IRequestHandler<GetBenefitEnrollmentsQuery, Result<IReadOnlyList<BenefitEnrollmentDto>>>
{
    public async Task<Result<IReadOnlyList<BenefitEnrollmentDto>>> Handle(GetBenefitEnrollmentsQuery request, CancellationToken ct)
    {
        var items = await db.BenefitEnrollments.AsNoTracking().OrderByDescending(x => x.EffectiveDate).Take(100).ToListAsync(ct);
        var emps = await db.Employees.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.FullName, ct);
        return items.Select(b => new BenefitEnrollmentDto(b.Id, b.EmployeeId, emps.GetValueOrDefault(b.EmployeeId, string.Empty), b.PlanName, b.EmployerContribution, b.EmployeeContribution, b.EffectiveDate, b.IsActive)).ToList();
    }
}
