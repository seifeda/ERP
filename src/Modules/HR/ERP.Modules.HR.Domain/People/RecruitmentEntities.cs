using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.HR.Domain.People;

public enum VacancyRequestStatus { Pending = 0, Approved = 1, Rejected = 2 }
public enum ApplicationStage { Applied = 0, Screening = 1, Interview = 2, Selected = 3, Rejected = 4, Withdrawn = 5 }
public enum OfferStatus { Pending = 0, Accepted = 1, Declined = 2, Expired = 3 }
public enum OnboardingTaskStatus { Pending = 0, InProgress = 1, Completed = 2, Cancelled = 3 }

public sealed class VacancyRequest : AggregateRoot, IAuditable
{
    private VacancyRequest() { }
    public Guid PositionId { get; private set; }
    public int Headcount { get; private set; }
    public string BusinessReason { get; private set; } = string.Empty;
    public DateOnly RequestedStartDate { get; private set; }
    public VacancyRequestStatus Status { get; private set; }
    public static Result<VacancyRequest> Submit(Guid tenantId, Guid positionId, int headcount, string reason, DateOnly requestedStartDate)
    {
        if (positionId == Guid.Empty || headcount < 1 || string.IsNullOrWhiteSpace(reason) || requestedStartDate == default)
            return Error.Validation("hr.vacancy_request.invalid", "Position, positive headcount, business reason, and requested start date are required.");
        var item = new VacancyRequest { PositionId = positionId, Headcount = headcount, BusinessReason = reason.Trim(), RequestedStartDate = requestedStartDate, Status = VacancyRequestStatus.Pending };
        item.AssignTenant(tenantId); return item;
    }
    public Result Decide(bool approve)
    {
        if (Status != VacancyRequestStatus.Pending) return Error.Conflict("hr.vacancy_request.decided", "Vacancy request has already been decided.");
        Status = approve ? VacancyRequestStatus.Approved : VacancyRequestStatus.Rejected; return Result.Success();
    }
}

public sealed class Vacancy : AggregateRoot, IAuditable
{
    private Vacancy() { }
    public Guid VacancyRequestId { get; private set; }
    public Guid PositionId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public DateOnly OpenDate { get; private set; }
    public DateOnly CloseDate { get; private set; }
    public bool IsPublished { get; private set; }
    public bool IsClosed { get; private set; }
    public static Result<Vacancy> Create(Guid tenantId, VacancyRequest request, Position position, string code, string description, DateOnly openDate, DateOnly closeDate)
    {
        if (request.Status != VacancyRequestStatus.Approved || request.PositionId != position.Id || string.IsNullOrWhiteSpace(code) || closeDate < openDate || string.IsNullOrWhiteSpace(description))
            return Error.Validation("hr.vacancy.invalid", "Use an approved request and matching position with valid dates, code, and description.");
        var item = new Vacancy { VacancyRequestId = request.Id, PositionId = position.Id, Code = code.Trim().ToUpperInvariant(), Title = position.Title,
            Description = description.Trim(), OpenDate = openDate, CloseDate = closeDate };
        item.AssignTenant(tenantId); return item;
    }
    public Result Publish(DateOnly today)
    {
        if (IsPublished || IsClosed || today > CloseDate || today < OpenDate) return Error.Conflict("hr.vacancy.not_publishable", "Vacancy is already published, closed, or outside its publication dates.");
        IsPublished = true; return Result.Success();
    }
    public void Close() => IsClosed = true;
}

public sealed class Candidate : AggregateRoot, IAuditable
{
    private Candidate() { }
    public string FullName { get; private set; } = string.Empty;
    public string Email { get; private set; } = string.Empty;
    public string Phone { get; private set; } = string.Empty;
    public DateOnly? DateOfBirth { get; private set; }
    public string ProfileReference { get; private set; } = string.Empty;
    public static Result<Candidate> Register(Guid tenantId, string fullName, string email, string phone, DateOnly? dateOfBirth, string profileReference)
    {
        if (string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(email) || email.Length > 254 || phone?.Length > 40 ||
            (dateOfBirth.HasValue && dateOfBirth >= DateOnly.FromDateTime(DateTime.UtcNow)))
            return Error.Validation("hr.candidate.invalid", "Provide a valid candidate name, email, phone, and date of birth.");
        var item = new Candidate { FullName = fullName.Trim(), Email = email.Trim().ToLowerInvariant(), Phone = phone?.Trim() ?? string.Empty,
            DateOfBirth = dateOfBirth, ProfileReference = profileReference?.Trim() ?? string.Empty };
        item.AssignTenant(tenantId); return item;
    }
}

public sealed class JobApplication : AggregateRoot, IAuditable
{
    private JobApplication() { }
    public Guid VacancyId { get; private set; }
    public Guid CandidateId { get; private set; }
    public DateOnly AppliedOn { get; private set; }
    public ApplicationStage Stage { get; private set; }
    public string AssessmentNotes { get; private set; } = string.Empty;
    public static Result<JobApplication> Apply(Guid tenantId, Guid vacancyId, Guid candidateId, DateOnly appliedOn)
    {
        if (vacancyId == Guid.Empty || candidateId == Guid.Empty || appliedOn == default) return Error.Validation("hr.application.invalid", "Vacancy, candidate, and application date are required.");
        var item = new JobApplication { VacancyId = vacancyId, CandidateId = candidateId, AppliedOn = appliedOn, Stage = ApplicationStage.Applied };
        item.AssignTenant(tenantId); return item;
    }
    public Result Advance(ApplicationStage stage, string notes)
    {
        if (Stage is ApplicationStage.Rejected or ApplicationStage.Withdrawn or ApplicationStage.Selected || !Enum.IsDefined(stage) || stage == ApplicationStage.Applied)
            return Error.Conflict("hr.application.stage_invalid", "Application cannot move to that stage.");
        var isForward = stage == ApplicationStage.Rejected || stage == ApplicationStage.Withdrawn ||
            (Stage == ApplicationStage.Applied && stage is ApplicationStage.Screening or ApplicationStage.Interview or ApplicationStage.Selected) ||
            (Stage == ApplicationStage.Screening && stage is ApplicationStage.Interview or ApplicationStage.Selected) ||
            (Stage == ApplicationStage.Interview && stage == ApplicationStage.Selected);
        if (!isForward) return Error.Conflict("hr.application.stage_invalid", "Application stages cannot move backwards or out of a terminal state.");
        Stage = stage; AssessmentNotes = notes?.Trim() ?? string.Empty; return Result.Success();
    }
}

public sealed class CandidateInterview : AggregateRoot, IAuditable
{
    private CandidateInterview() { }
    public Guid ApplicationId { get; private set; }
    public DateTimeOffset ScheduledAt { get; private set; }
    public string Interviewer { get; private set; } = string.Empty;
    public string LocationOrLink { get; private set; } = string.Empty;
    public string Feedback { get; private set; } = string.Empty;
    public decimal? Score { get; private set; }
    public static Result<CandidateInterview> Schedule(Guid tenantId, Guid applicationId, DateTimeOffset at, string interviewer, string locationOrLink)
    {
        if (applicationId == Guid.Empty || string.IsNullOrWhiteSpace(interviewer) || interviewer.Length > 200 || locationOrLink?.Length > 500)
            return Error.Validation("hr.interview.invalid", "Application and interviewer are required; location/link must be under 500 characters.");
        var item = new CandidateInterview { ApplicationId = applicationId, ScheduledAt = at, Interviewer = interviewer.Trim(), LocationOrLink = locationOrLink?.Trim() ?? string.Empty };
        item.AssignTenant(tenantId); return item;
    }
    public Result RecordFeedback(string feedback, decimal score)
    {
        if (string.IsNullOrWhiteSpace(feedback) || score is < 0 or > 100) return Error.Validation("hr.interview.feedback_invalid", "Feedback and a score from 0 to 100 are required.");
        Feedback = feedback.Trim(); Score = score; return Result.Success();
    }
}

public sealed class JobOffer : AggregateRoot, IAuditable
{
    private JobOffer() { }
    public Guid ApplicationId { get; private set; }
    public decimal MonthlySalary { get; private set; }
    public string CurrencyCode { get; private set; } = "ETB";
    public DateOnly ProposedHireDate { get; private set; }
    public DateOnly ExpiresOn { get; private set; }
    public OfferStatus Status { get; private set; }
    public Guid? EmployeeId { get; private set; }
    public static Result<JobOffer> Create(Guid tenantId, Guid applicationId, decimal monthlySalary, string currencyCode, DateOnly hireDate, DateOnly expiresOn)
    {
        if (applicationId == Guid.Empty || monthlySalary < 0 || currencyCode?.Trim().Length != 3 || hireDate == default || expiresOn < DateOnly.FromDateTime(DateTime.UtcNow) || expiresOn >= hireDate)
            return Error.Validation("hr.offer.invalid", "Provide a valid salary, currency, hire date, and expiry before the proposed hire date.");
        var item = new JobOffer { ApplicationId = applicationId, MonthlySalary = decimal.Round(monthlySalary, 4), CurrencyCode = currencyCode.Trim().ToUpperInvariant(),
            ProposedHireDate = hireDate, ExpiresOn = expiresOn, Status = OfferStatus.Pending };
        item.AssignTenant(tenantId); return item;
    }
    public Result Decide(bool accept, DateOnly today)
    {
        if (Status != OfferStatus.Pending) return Error.Conflict("hr.offer.decided", "Offer has already been decided.");
        if (today > ExpiresOn) { Status = OfferStatus.Expired; return Error.Conflict("hr.offer.expired", "Offer has expired."); }
        Status = accept ? OfferStatus.Accepted : OfferStatus.Declined; return Result.Success();
    }
    public Result LinkEmployee(Guid employeeId)
    {
        if (Status != OfferStatus.Accepted || employeeId == Guid.Empty || EmployeeId.HasValue) return Error.Conflict("hr.offer.conversion_invalid", "Only an accepted, unconverted offer can be linked to an employee.");
        EmployeeId = employeeId; return Result.Success();
    }
}

public sealed class OnboardingTask : AggregateRoot, IAuditable
{
    private OnboardingTask() { }
    public Guid EmployeeId { get; private set; }
    public Guid OfferId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string OwnerRole { get; private set; } = string.Empty;
    public DateOnly DueDate { get; private set; }
    public OnboardingTaskStatus Status { get; private set; }
    public static OnboardingTask Create(Guid tenantId, Guid employeeId, Guid offerId, string title, string ownerRole, DateOnly dueDate)
    {
        var item = new OnboardingTask { EmployeeId = employeeId, OfferId = offerId, Title = title, OwnerRole = ownerRole, DueDate = dueDate, Status = OnboardingTaskStatus.Pending };
        item.AssignTenant(tenantId); return item;
    }
    public Result Complete()
    {
        if (Status == OnboardingTaskStatus.Completed || Status == OnboardingTaskStatus.Cancelled) return Error.Conflict("hr.onboarding_task.closed", "Onboarding task is already closed.");
        Status = OnboardingTaskStatus.Completed; return Result.Success();
    }
}
