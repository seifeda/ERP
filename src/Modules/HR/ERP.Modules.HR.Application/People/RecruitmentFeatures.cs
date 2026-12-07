using ERP.Modules.HR.Application.Abstractions;
using ERP.Modules.HR.Contracts.Events;
using ERP.Modules.HR.Domain.People;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.HR.Application.People;

public sealed record VacancyDto(Guid Id, Guid VacancyRequestId, Guid PositionId, string Code, string Title, string Description, DateOnly OpenDate, DateOnly CloseDate, bool IsPublished, bool IsClosed);
public sealed record VacancyRequestDto(Guid Id, Guid PositionId, string PositionTitle, int Headcount, string BusinessReason, DateOnly RequestedStartDate, VacancyRequestStatus Status);
public sealed record RecruitmentApplicationDto(Guid Id, Guid VacancyId, Guid CandidateId, string CandidateName, string CandidateEmail, DateOnly AppliedOn, ApplicationStage Stage, string AssessmentNotes);
public sealed record JobOfferDto(Guid Id, Guid ApplicationId, string CandidateName, decimal MonthlySalary, string CurrencyCode, DateOnly ProposedHireDate, DateOnly ExpiresOn, OfferStatus Status, Guid? EmployeeId);
public sealed record OnboardingTaskDto(Guid Id, Guid EmployeeId, string Title, string OwnerRole, DateOnly DueDate, OnboardingTaskStatus Status);

public sealed record SubmitVacancyRequestCommand(Guid PositionId, int Headcount, string BusinessReason, DateOnly RequestedStartDate) : ICommand<Guid>;
public sealed class SubmitVacancyRequestHandler(IHrDbContext db, ITenantContext tenant) : IRequestHandler<SubmitVacancyRequestCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(SubmitVacancyRequestCommand r, CancellationToken ct)
    {
        var position = await db.Positions.FirstOrDefaultAsync(x => x.Id == r.PositionId && x.IsActive, ct);
        if (position is null) return Error.NotFound("hr.position.not_found", "Active position not found.");
        var reserved = await db.VacancyRequests.Where(x => x.PositionId == r.PositionId && x.Status != VacancyRequestStatus.Rejected).SumAsync(x => (int?)x.Headcount, ct) ?? 0;
        var available = position.ApprovedHeadcount - position.OccupiedHeadcount - reserved;
        if (r.Headcount > available) return Error.Conflict("hr.position.capacity", $"Only {Math.Max(0, available)} approved position(s) remain unoccupied and unreserved.");
        var result = VacancyRequest.Submit(tenant.TenantId, r.PositionId, r.Headcount, r.BusinessReason, r.RequestedStartDate);
        if (result.IsFailure) return result.Error;
        db.VacancyRequests.Add(result.Value); await db.SaveChangesAsync(ct); return result.Value.Id;
    }
}
public sealed record DecideVacancyRequestCommand(Guid RequestId, bool Approve) : ICommand;
public sealed class DecideVacancyRequestHandler(IHrDbContext db) : IRequestHandler<DecideVacancyRequestCommand, Result>
{
    public async Task<Result> Handle(DecideVacancyRequestCommand r, CancellationToken ct)
    {
        var item = await db.VacancyRequests.FirstOrDefaultAsync(x => x.Id == r.RequestId, ct); if (item is null) return Error.NotFound("hr.vacancy_request.not_found", "Vacancy request not found.");
        if (r.Approve)
        {
            var p = await db.Positions.FirstOrDefaultAsync(x => x.Id == item.PositionId, ct);
            var otherReserved = await db.VacancyRequests.Where(x => x.PositionId == item.PositionId && x.Id != item.Id && x.Status == VacancyRequestStatus.Approved).SumAsync(x => (int?)x.Headcount, ct) ?? 0;
            if (p is null || p.ApprovedHeadcount - p.OccupiedHeadcount - otherReserved < item.Headcount)
                return Error.Conflict("hr.position.capacity", "The position no longer has enough unreserved approved headcount.");
        }
        var result = item.Decide(r.Approve); if (result.IsFailure) return result; await db.SaveChangesAsync(ct); return Result.Success();
    }
}
public sealed record GetVacancyRequestsQuery : IQuery<IReadOnlyList<VacancyRequestDto>>;
public sealed class GetVacancyRequestsHandler(IHrDbContext db) : IRequestHandler<GetVacancyRequestsQuery, Result<IReadOnlyList<VacancyRequestDto>>>
{
    public async Task<Result<IReadOnlyList<VacancyRequestDto>>> Handle(GetVacancyRequestsQuery r, CancellationToken ct)
    {
        var rows = await (from v in db.VacancyRequests.AsNoTracking()
            join p in db.Positions.AsNoTracking() on v.PositionId equals p.Id
            orderby v.RequestedStartDate descending
            select new VacancyRequestDto(v.Id, v.PositionId, p.Title, v.Headcount, v.BusinessReason, v.RequestedStartDate, v.Status)).Take(300).ToListAsync(ct);
        return rows;
    }
}
public sealed record CreateVacancyCommand(Guid VacancyRequestId, string Code, string Description, DateOnly OpenDate, DateOnly CloseDate) : ICommand<VacancyDto>;
public sealed class CreateVacancyHandler(IHrDbContext db, ITenantContext tenant) : IRequestHandler<CreateVacancyCommand, Result<VacancyDto>>
{
    public async Task<Result<VacancyDto>> Handle(CreateVacancyCommand r, CancellationToken ct)
    {
        var request = await db.VacancyRequests.FirstOrDefaultAsync(x => x.Id == r.VacancyRequestId, ct);
        if (request is null) return Error.NotFound("hr.vacancy_request.not_found", "Vacancy request not found.");
        var position = await db.Positions.FirstOrDefaultAsync(x => x.Id == request.PositionId, ct);
        if (position is null) return Error.NotFound("hr.position.not_found", "Position not found.");
        var result = Vacancy.Create(tenant.TenantId, request, position, r.Code, r.Description, r.OpenDate, r.CloseDate); if (result.IsFailure) return result.Error;
        var vacancy = result.Value; db.Vacancies.Add(vacancy); await db.SaveChangesAsync(ct);
        return Map(vacancy);
    }
    internal static VacancyDto Map(Vacancy v) => new(v.Id, v.VacancyRequestId, v.PositionId, v.Code, v.Title, v.Description, v.OpenDate, v.CloseDate, v.IsPublished, v.IsClosed);
}
public sealed record PublishVacancyCommand(Guid VacancyId) : ICommand;
public sealed class PublishVacancyHandler(IHrDbContext db) : IRequestHandler<PublishVacancyCommand, Result>
{
    public async Task<Result> Handle(PublishVacancyCommand r, CancellationToken ct)
    {
        var item = await db.Vacancies.FirstOrDefaultAsync(x => x.Id == r.VacancyId, ct); if (item is null) return Error.NotFound("hr.vacancy.not_found", "Vacancy not found.");
        var result = item.Publish(DateOnly.FromDateTime(DateTime.UtcNow)); if (result.IsFailure) return result;
        await db.SaveChangesAsync(ct); return Result.Success();
    }
}
public sealed record GetVacanciesQuery(bool PublishedOnly = false) : IQuery<IReadOnlyList<VacancyDto>>;
public sealed class GetVacanciesHandler(IHrDbContext db) : IRequestHandler<GetVacanciesQuery, Result<IReadOnlyList<VacancyDto>>>
{
    public async Task<Result<IReadOnlyList<VacancyDto>>> Handle(GetVacanciesQuery r, CancellationToken ct)
    {
        var query = db.Vacancies.AsNoTracking().AsQueryable(); if (r.PublishedOnly) query = query.Where(x => x.IsPublished && !x.IsClosed);
        return (await query.OrderByDescending(x => x.OpenDate).ToListAsync(ct)).Select(CreateVacancyHandler.Map).ToList();
    }
}

public sealed record ApplyToVacancyCommand(Guid VacancyId, string FullName, string Email, string Phone, DateOnly? DateOfBirth, string ProfileReference) : ICommand<Guid>;
public sealed class ApplyToVacancyHandler(IHrDbContext db, ITenantContext tenant) : IRequestHandler<ApplyToVacancyCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(ApplyToVacancyCommand r, CancellationToken ct)
    {
        var vacancy = await db.Vacancies.FirstOrDefaultAsync(x => x.Id == r.VacancyId, ct);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (vacancy is null || !vacancy.IsPublished || vacancy.IsClosed || today < vacancy.OpenDate || today > vacancy.CloseDate)
            return Error.NotFound("hr.vacancy.unavailable", "Published vacancy is not accepting applications.");
        var email = r.Email.Trim().ToLowerInvariant();
        var candidate = await db.Candidates.FirstOrDefaultAsync(x => x.Email == email, ct);
        if (candidate is null)
        {
            var candidateResult = Candidate.Register(tenant.TenantId, r.FullName, email, r.Phone, r.DateOfBirth, r.ProfileReference);
            if (candidateResult.IsFailure) return candidateResult.Error;
            candidate = candidateResult.Value; db.Candidates.Add(candidate);
        }
        var application = JobApplication.Apply(tenant.TenantId, vacancy.Id, candidate.Id, today);
        if (application.IsFailure) return application.Error;
        db.JobApplications.Add(application.Value); await db.SaveChangesAsync(ct); return application.Value.Id;
    }
}
public sealed record SetApplicationStageCommand(Guid ApplicationId, ApplicationStage Stage, string AssessmentNotes) : ICommand;
public sealed class SetApplicationStageHandler(IHrDbContext db) : IRequestHandler<SetApplicationStageCommand, Result>
{
    public async Task<Result> Handle(SetApplicationStageCommand r, CancellationToken ct)
    {
        var item = await db.JobApplications.FirstOrDefaultAsync(x => x.Id == r.ApplicationId, ct); if (item is null) return Error.NotFound("hr.application.not_found", "Application not found.");
        var result = item.Advance(r.Stage, r.AssessmentNotes); if (result.IsFailure) return result; await db.SaveChangesAsync(ct); return Result.Success();
    }
}
public sealed record GetApplicationsQuery(Guid? VacancyId = null) : IQuery<IReadOnlyList<RecruitmentApplicationDto>>;
public sealed class GetApplicationsHandler(IHrDbContext db) : IRequestHandler<GetApplicationsQuery, Result<IReadOnlyList<RecruitmentApplicationDto>>>
{
    public async Task<Result<IReadOnlyList<RecruitmentApplicationDto>>> Handle(GetApplicationsQuery r, CancellationToken ct)
    {
        var query = from a in db.JobApplications.AsNoTracking() join c in db.Candidates.AsNoTracking() on a.CandidateId equals c.Id select new { a, c };
        if (r.VacancyId.HasValue) query = query.Where(x => x.a.VacancyId == r.VacancyId.Value);
        var rows = await query.OrderByDescending(x => x.a.AppliedOn).Take(500).ToListAsync(ct);
        return rows.Select(x => new RecruitmentApplicationDto(x.a.Id, x.a.VacancyId, x.a.CandidateId, x.c.FullName, x.c.Email, x.a.AppliedOn, x.a.Stage, x.a.AssessmentNotes)).ToList();
    }
}

public sealed record ScheduleInterviewCommand(Guid ApplicationId, DateTimeOffset ScheduledAt, string Interviewer, string LocationOrLink) : ICommand<Guid>;
public sealed class ScheduleInterviewHandler(IHrDbContext db, ITenantContext tenant) : IRequestHandler<ScheduleInterviewCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(ScheduleInterviewCommand r, CancellationToken ct)
    {
        var application = await db.JobApplications.FirstOrDefaultAsync(x => x.Id == r.ApplicationId, ct); if (application is null) return Error.NotFound("hr.application.not_found", "Application not found.");
        var interview = CandidateInterview.Schedule(tenant.TenantId, application.Id, r.ScheduledAt, r.Interviewer, r.LocationOrLink); if (interview.IsFailure) return interview.Error;
        if (application.Stage is ApplicationStage.Applied or ApplicationStage.Screening)
        { var advance = application.Advance(ApplicationStage.Interview, "Interview scheduled"); if (advance.IsFailure) return advance.Error; }
        db.CandidateInterviews.Add(interview.Value); await db.SaveChangesAsync(ct); return interview.Value.Id;
    }
}
public sealed record RecordInterviewFeedbackCommand(Guid InterviewId, string Feedback, decimal Score) : ICommand;
public sealed class RecordInterviewFeedbackHandler(IHrDbContext db) : IRequestHandler<RecordInterviewFeedbackCommand, Result>
{
    public async Task<Result> Handle(RecordInterviewFeedbackCommand r, CancellationToken ct)
    {
        var item = await db.CandidateInterviews.FirstOrDefaultAsync(x => x.Id == r.InterviewId, ct); if (item is null) return Error.NotFound("hr.interview.not_found", "Interview not found.");
        var result = item.RecordFeedback(r.Feedback, r.Score); if (result.IsFailure) return result; await db.SaveChangesAsync(ct); return Result.Success();
    }
}

public sealed record CreateJobOfferCommand(Guid ApplicationId, decimal MonthlySalary, string CurrencyCode, DateOnly ProposedHireDate, DateOnly ExpiresOn) : ICommand<Guid>;
public sealed class CreateJobOfferHandler(IHrDbContext db, ITenantContext tenant) : IRequestHandler<CreateJobOfferCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(CreateJobOfferCommand r, CancellationToken ct)
    {
        var app = await db.JobApplications.FirstOrDefaultAsync(x => x.Id == r.ApplicationId, ct);
        if (app is null) return Error.NotFound("hr.application.not_found", "Application not found.");
        if (app.Stage != ApplicationStage.Selected) return Error.Conflict("hr.offer.application_not_selected", "Only a selected applicant can receive an offer.");
        var result = JobOffer.Create(tenant.TenantId, app.Id, r.MonthlySalary, r.CurrencyCode, r.ProposedHireDate, r.ExpiresOn); if (result.IsFailure) return result.Error;
        db.JobOffers.Add(result.Value); await db.SaveChangesAsync(ct); return result.Value.Id;
    }
}
public sealed record GetJobOffersQuery : IQuery<IReadOnlyList<JobOfferDto>>;
public sealed class GetJobOffersHandler(IHrDbContext db) : IRequestHandler<GetJobOffersQuery, Result<IReadOnlyList<JobOfferDto>>>
{
    public async Task<Result<IReadOnlyList<JobOfferDto>>> Handle(GetJobOffersQuery r, CancellationToken ct)
    {
        var rows = await (from o in db.JobOffers.AsNoTracking()
            join a in db.JobApplications.AsNoTracking() on o.ApplicationId equals a.Id
            join c in db.Candidates.AsNoTracking() on a.CandidateId equals c.Id
            orderby o.ExpiresOn descending
            select new JobOfferDto(o.Id, o.ApplicationId, c.FullName, o.MonthlySalary, o.CurrencyCode, o.ProposedHireDate, o.ExpiresOn, o.Status, o.EmployeeId)).Take(300).ToListAsync(ct);
        return rows;
    }
}
public sealed record DecideJobOfferCommand(Guid OfferId, bool Accept) : ICommand;
public sealed class DecideJobOfferHandler(IHrDbContext db) : IRequestHandler<DecideJobOfferCommand, Result>
{
    public async Task<Result> Handle(DecideJobOfferCommand r, CancellationToken ct)
    {
        var offer = await db.JobOffers.FirstOrDefaultAsync(x => x.Id == r.OfferId, ct); if (offer is null) return Error.NotFound("hr.offer.not_found", "Offer not found.");
        var result = offer.Decide(r.Accept, DateOnly.FromDateTime(DateTime.UtcNow));
        if (result.IsFailure)
        {
            if (result.Error.Code == "hr.offer.expired") await db.SaveChangesAsync(ct);
            return result;
        }
        await db.SaveChangesAsync(ct); return Result.Success();
    }
}

public sealed record ConvertOfferToEmployeeCommand(Guid OfferId, string EmpCode, EmploymentType EmploymentType = EmploymentType.FullTime) : ICommand<EmployeeDto>;
public sealed class ConvertOfferToEmployeeHandler(IHrDbContext db, ITenantContext tenant) : IRequestHandler<ConvertOfferToEmployeeCommand, Result<EmployeeDto>>
{
    public async Task<Result<EmployeeDto>> Handle(ConvertOfferToEmployeeCommand r, CancellationToken ct)
    {
        var offer = await db.JobOffers.FirstOrDefaultAsync(x => x.Id == r.OfferId, ct); if (offer is null) return Error.NotFound("hr.offer.not_found", "Offer not found.");
        if (offer.Status != OfferStatus.Accepted || offer.EmployeeId.HasValue) return Error.Conflict("hr.offer.conversion_invalid", "Offer must be accepted and not previously converted.");
        var application = await db.JobApplications.FirstAsync(x => x.Id == offer.ApplicationId, ct);
        var candidate = await db.Candidates.FirstAsync(x => x.Id == application.CandidateId, ct);
        var vacancy = await db.Vacancies.FirstAsync(x => x.Id == application.VacancyId, ct);
        var position = await db.Positions.FirstOrDefaultAsync(x => x.Id == vacancy.PositionId && x.IsActive, ct);
        if (position is null) return Error.Conflict("hr.position.inactive", "The vacancy position is no longer active.");
        var code = r.EmpCode.Trim().ToUpperInvariant();
        if (await db.Employees.AnyAsync(x => x.EmpCode == code, ct)) return Error.Conflict("hr.employee.duplicate", $"Employee code '{code}' already exists.");
        var employeeResult = Employee.Onboard(tenant.TenantId, code, candidate.FullName, candidate.Email, offer.MonthlySalary, offer.ProposedHireDate,
            organizationId: position.OrganizationId, organizationUnitId: position.OrganizationUnitId, positionId: position.Id,
            phone: candidate.Phone, dateOfBirth: candidate.DateOfBirth, employmentType: r.EmploymentType);
        if (employeeResult.IsFailure) return employeeResult.Error;
        var employee = employeeResult.Value;
        var capacity = position.AdjustOccupiedHeadcount(1); if (capacity.IsFailure) return capacity.Error;
        var link = offer.LinkEmployee(employee.Id); if (link.IsFailure) return link.Error;
        db.Employees.Add(employee);
        db.EmploymentHistory.Add(EmploymentHistory.Record(tenant.TenantId, employee.Id, null, null, null, position.OrganizationId, position.OrganizationUnitId,
            position.Id, EmploymentChangeType.Onboarded, employee.HireDate, "Hired through recruitment", employee.EmploymentType));
        var currency = await db.Organizations.Where(x => x.Id == position.OrganizationId).Select(x => x.CurrencyCode).FirstAsync(ct);
        db.CompensationHistory.Add(CompensationHistory.Record(tenant.TenantId, employee.Id, employee.BaseMonthlySalary, currency, employee.HireDate, "Recruitment offer"));
        foreach (var task in new[] { ("Sign employment contract", "HR", 0), ("Collect identity and tax documents", "HR", 2), ("Provision account and equipment", "IT", 2), ("Complete workplace induction", "Manager", 5), ("Configure payroll and benefits", "Payroll", 1) })
            db.OnboardingTasks.Add(OnboardingTask.Create(tenant.TenantId, employee.Id, offer.Id, task.Item1, task.Item2, employee.HireDate.AddDays(task.Item3)));
        db.StageIntegrationEvent(new EmployeeOnboarded(tenant.TenantId, employee.Id, employee.EmpCode, employee.FullName));
        await db.SaveChangesAsync(ct);
        return new EmployeeDto(employee.Id, employee.EmpCode, employee.FullName, employee.Email, employee.BaseMonthlySalary, employee.HireDate, employee.Status,
            employee.OrganizationId, employee.OrganizationUnitId, employee.PositionId, employee.EmploymentType, employee.Phone, employee.DateOfBirth, employee.Gender, employee.Address, employee.IdentityUserId);
    }
}
public sealed record GetOnboardingTasksQuery(Guid? EmployeeId = null) : IQuery<IReadOnlyList<OnboardingTaskDto>>;
public sealed class GetOnboardingTasksHandler(IHrDbContext db) : IRequestHandler<GetOnboardingTasksQuery, Result<IReadOnlyList<OnboardingTaskDto>>>
{
    public async Task<Result<IReadOnlyList<OnboardingTaskDto>>> Handle(GetOnboardingTasksQuery r, CancellationToken ct)
    {
        var q = db.OnboardingTasks.AsNoTracking().AsQueryable(); if (r.EmployeeId.HasValue) q = q.Where(x => x.EmployeeId == r.EmployeeId.Value);
        return (await q.OrderBy(x => x.DueDate).ToListAsync(ct)).Select(x => new OnboardingTaskDto(x.Id, x.EmployeeId, x.Title, x.OwnerRole, x.DueDate, x.Status)).ToList();
    }
}
public sealed record CompleteOnboardingTaskCommand(Guid TaskId) : ICommand;
public sealed class CompleteOnboardingTaskHandler(IHrDbContext db) : IRequestHandler<CompleteOnboardingTaskCommand, Result>
{
    public async Task<Result> Handle(CompleteOnboardingTaskCommand r, CancellationToken ct)
    {
        var item = await db.OnboardingTasks.FirstOrDefaultAsync(x => x.Id == r.TaskId, ct); if (item is null) return Error.NotFound("hr.onboarding_task.not_found", "Onboarding task not found.");
        var result = item.Complete(); if (result.IsFailure) return result; await db.SaveChangesAsync(ct); return Result.Success();
    }
}
