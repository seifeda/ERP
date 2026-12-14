using ERP.Modules.HR.Application.Abstractions;
using ERP.Modules.HR.Contracts.Events;
using ERP.Modules.HR.Domain.People;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.HR.Application.People;

public sealed record EmployeeProfileDto(EmployeeDto Employee, IReadOnlyList<EmploymentHistoryDto> EmploymentHistory,
    IReadOnlyList<CompensationHistoryDto> CompensationHistory, IReadOnlyList<QualificationDto> Qualifications,
    IReadOnlyList<WorkExperienceDto> WorkExperience, IReadOnlyList<EmergencyContactDto> EmergencyContacts,
    IReadOnlyList<EmployeeDocumentDto> Documents, IReadOnlyList<EmployeeContractDto> Contracts,
    IReadOnlyList<DisciplinaryActionDto> DisciplinaryActions);
public sealed record EmploymentHistoryDto(EmploymentChangeType ChangeType, DateOnly EffectiveDate, Guid? PreviousOrganizationId,
    Guid? PreviousOrganizationUnitId, Guid? PreviousPositionId, Guid? OrganizationId, Guid? OrganizationUnitId, Guid? PositionId,
    string EmploymentType, string Reason);
public sealed record CompensationHistoryDto(decimal MonthlySalary, string CurrencyCode, DateOnly EffectiveDate, string Reason);
public sealed record QualificationDto(Guid Id, string QualificationType, string Institution, string Award, DateOnly? DateAwarded, DateOnly? ExpiresOn, string Reference);
public sealed record WorkExperienceDto(Guid Id, string Employer, string JobTitle, DateOnly StartDate, DateOnly? EndDate, string Description);
public sealed record EmergencyContactDto(Guid Id, string Name, string Relationship, string Phone, string Email);
public sealed record EmployeeDocumentDto(Guid Id, string DocumentType, string FileName, DateOnly? ExpiresOn);
public sealed record EmployeeContractDto(Guid Id, string ContractNumber, string ContractType, DateOnly StartDate, DateOnly? EndDate);
public sealed record DisciplinaryActionDto(Guid Id, string ActionType, string Description, DateOnly DecisionDate, DateOnly? ReviewDate, string Outcome);

public sealed record GetEmployeeProfileQuery(Guid EmployeeId) : IQuery<EmployeeProfileDto>;
public sealed class GetEmployeeProfileHandler(IHrDbContext db) : IRequestHandler<GetEmployeeProfileQuery, Result<EmployeeProfileDto>>
{
    public async Task<Result<EmployeeProfileDto>> Handle(GetEmployeeProfileQuery r, CancellationToken ct)
    {
        var e = await db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.Id == r.EmployeeId, ct);
        if (e is null) return Error.NotFound("hr.employee.not_found", "Employee not found.");
        var employee = new EmployeeDto(e.Id, e.EmpCode, e.FullName, e.Email, e.BaseMonthlySalary, e.HireDate,
            e.Status, e.OrganizationId, e.OrganizationUnitId, e.PositionId, e.EmploymentType, e.Phone, e.DateOfBirth, e.Gender, e.Address, e.IdentityUserId);
        return new EmployeeProfileDto(employee,
            await db.EmploymentHistory.AsNoTracking().Where(x => x.EmployeeId == e.Id).OrderByDescending(x => x.EffectiveDate)
                .Select(x => new EmploymentHistoryDto(x.ChangeType, x.EffectiveDate, x.PreviousOrganizationId, x.PreviousOrganizationUnitId,
                    x.PreviousPositionId, x.OrganizationId, x.OrganizationUnitId, x.PositionId, x.EmploymentType, x.Reason)).ToListAsync(ct),
            await db.CompensationHistory.AsNoTracking().Where(x => x.EmployeeId == e.Id).OrderByDescending(x => x.EffectiveDate)
                .Select(x => new CompensationHistoryDto(x.MonthlySalary, x.CurrencyCode, x.EffectiveDate, x.Reason)).ToListAsync(ct),
            await db.EmployeeQualifications.AsNoTracking().Where(x => x.EmployeeId == e.Id).OrderBy(x => x.DateAwarded)
                .Select(x => new QualificationDto(x.Id, x.QualificationType, x.Institution, x.Award, x.DateAwarded, x.ExpiresOn, x.Reference)).ToListAsync(ct),
            await db.EmployeeWorkExperiences.AsNoTracking().Where(x => x.EmployeeId == e.Id).OrderByDescending(x => x.StartDate)
                .Select(x => new WorkExperienceDto(x.Id, x.Employer, x.JobTitle, x.StartDate, x.EndDate, x.Description)).ToListAsync(ct),
            await db.EmployeeEmergencyContacts.AsNoTracking().Where(x => x.EmployeeId == e.Id)
                .Select(x => new EmergencyContactDto(x.Id, x.Name, x.Relationship, x.Phone, x.Email)).ToListAsync(ct),
            await db.EmployeeDocuments.AsNoTracking().Where(x => x.EmployeeId == e.Id)
                .Select(x => new EmployeeDocumentDto(x.Id, x.DocumentType, x.FileName, x.ExpiresOn)).ToListAsync(ct),
            await db.EmployeeContracts.AsNoTracking().Where(x => x.EmployeeId == e.Id).OrderByDescending(x => x.StartDate)
                .Select(x => new EmployeeContractDto(x.Id, x.ContractNumber, x.ContractType, x.StartDate, x.EndDate)).ToListAsync(ct),
            await db.EmployeeDisciplinaryActions.AsNoTracking().Where(x => x.EmployeeId == e.Id).OrderByDescending(x => x.DecisionDate)
                .Select(x => new DisciplinaryActionDto(x.Id, x.ActionType, x.Description, x.DecisionDate, x.ReviewDate, x.Outcome)).ToListAsync(ct));
    }
}

public sealed record UpdateEmployeePersonalDetailsCommand(Guid EmployeeId, string FullName, string Email, string Phone,
    DateOnly? DateOfBirth, string Gender, string Address) : ICommand;
public sealed class UpdateEmployeePersonalDetailsValidator : AbstractValidator<UpdateEmployeePersonalDetailsCommand>
{
    public UpdateEmployeePersonalDetailsValidator() { RuleFor(x => x.FullName).NotEmpty().MaximumLength(200); RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Phone).MaximumLength(40); RuleFor(x => x.Gender).MaximumLength(40); RuleFor(x => x.Address).MaximumLength(500); }
}
public sealed class UpdateEmployeePersonalDetailsHandler(IHrDbContext db) : IRequestHandler<UpdateEmployeePersonalDetailsCommand, Result>
{
    public async Task<Result> Handle(UpdateEmployeePersonalDetailsCommand r, CancellationToken ct)
    {
        var employee = await db.Employees.FirstOrDefaultAsync(x => x.Id == r.EmployeeId, ct);
        if (employee is null) return Error.NotFound("hr.employee.not_found", "Employee not found.");
        var result = employee.UpdatePersonalDetails(r.FullName, r.Email, r.Phone, r.DateOfBirth, r.Gender, r.Address);
        if (result.IsFailure) return result; await db.SaveChangesAsync(ct); return Result.Success();
    }
}

public sealed record LinkEmployeeIdentityCommand(Guid EmployeeId, string IdentityUserId) : ICommand;
public sealed class LinkEmployeeIdentityHandler(IHrDbContext db) : IRequestHandler<LinkEmployeeIdentityCommand, Result>
{
    public async Task<Result> Handle(LinkEmployeeIdentityCommand r, CancellationToken ct)
    {
        var employee = await db.Employees.FirstOrDefaultAsync(x => x.Id == r.EmployeeId, ct);
        if (employee is null) return Error.NotFound("hr.employee.not_found", "Employee not found.");
        if (await db.Employees.AnyAsync(x => x.Id != employee.Id && x.IdentityUserId == r.IdentityUserId, ct))
            return Error.Conflict("hr.employee.identity_already_linked", "This sign-in user is already linked to another employee in this tenant.");
        var result = employee.LinkIdentityUser(r.IdentityUserId); if (result.IsFailure) return result;
        await db.SaveChangesAsync(ct); return Result.Success();
    }
}

public sealed record ChangeEmployeeAssignmentCommand(Guid EmployeeId, Guid OrganizationId, Guid OrganizationUnitId,
    Guid PositionId, EmploymentType EmploymentType, EmploymentChangeType ChangeType, DateOnly EffectiveDate, string Reason) : ICommand;
public sealed class ChangeEmployeeAssignmentValidator : AbstractValidator<ChangeEmployeeAssignmentCommand>
{
    public ChangeEmployeeAssignmentValidator() { RuleFor(x => x.EmployeeId).NotEmpty(); RuleFor(x => x.OrganizationId).NotEmpty();
        RuleFor(x => x.OrganizationUnitId).NotEmpty(); RuleFor(x => x.PositionId).NotEmpty(); RuleFor(x => x.EmploymentType).IsInEnum();
        RuleFor(x => x.ChangeType).Must(x => x is EmploymentChangeType.Transferred or EmploymentChangeType.Promoted or EmploymentChangeType.PositionChanged);
        RuleFor(x => x.EffectiveDate).NotEmpty(); RuleFor(x => x.Reason).NotEmpty().MaximumLength(500); }
}
public sealed class ChangeEmployeeAssignmentHandler(IHrDbContext db, ITenantContext tenant)
    : IRequestHandler<ChangeEmployeeAssignmentCommand, Result>
{
    public async Task<Result> Handle(ChangeEmployeeAssignmentCommand r, CancellationToken ct)
    {
        var employee = await db.Employees.FirstOrDefaultAsync(x => x.Id == r.EmployeeId, ct);
        if (employee is null) return Error.NotFound("hr.employee.not_found", "Employee not found.");
        if (employee.Status == EmployeeStatus.Terminated) return Error.Conflict("hr.employee.terminated", "A terminated employee cannot be reassigned.");
        if (r.EffectiveDate < employee.HireDate) return Error.Validation("hr.employee.assignment_date", "Assignment date cannot be before hire date.");
        var latestAssignment = await db.EmploymentHistory.Where(x => x.EmployeeId == employee.Id)
            .OrderByDescending(x => x.EffectiveDate).Select(x => (DateOnly?)x.EffectiveDate).FirstOrDefaultAsync(ct);
        if (latestAssignment.HasValue && r.EffectiveDate < latestAssignment.Value)
            return Error.Validation("hr.employee.assignment_order", "An assignment cannot be backdated before the most recent employment change.");
        var position = await db.Positions.FirstOrDefaultAsync(x => x.Id == r.PositionId && x.OrganizationId == r.OrganizationId &&
            x.OrganizationUnitId == r.OrganizationUnitId && x.IsActive && x.EffectiveFrom <= r.EffectiveDate &&
            (x.EffectiveTo == null || x.EffectiveTo >= r.EffectiveDate), ct);
        if (position is null) return Error.Validation("hr.employee.position_invalid", "Selected active position must match the organization and unit on the effective date.");
        var isSame = employee.PositionId == position.Id;
        if (!isSame && position.OccupiedHeadcount >= position.ApprovedHeadcount) return Error.Conflict("hr.position.capacity", "Selected position has no approved vacancies.");
        var previousOrg = employee.OrganizationId; var previousUnit = employee.OrganizationUnitId; var previousPosition = employee.PositionId;
        var changed = employee.ChangeAssignment(r.OrganizationId, r.OrganizationUnitId, r.PositionId, r.EmploymentType);
        if (changed.IsFailure) return changed;
        if (!isSame)
        {
            if (previousPosition is { } oldId)
            {
                var oldPosition = await db.Positions.FirstOrDefaultAsync(x => x.Id == oldId, ct);
                if (oldPosition is not null) oldPosition.AdjustOccupiedHeadcount(-1);
            }
            var capacity = position.AdjustOccupiedHeadcount(1); if (capacity.IsFailure) return capacity;
        }
        db.EmploymentHistory.Add(EmploymentHistory.Record(tenant.TenantId, employee.Id, previousOrg, previousUnit, previousPosition,
            employee.OrganizationId, employee.OrganizationUnitId, employee.PositionId, r.ChangeType, r.EffectiveDate, r.Reason, r.EmploymentType));
        db.StageIntegrationEvent(new EmployeeAssignmentChanged(tenant.TenantId, employee.Id, employee.EmpCode, r.OrganizationId, r.OrganizationUnitId, r.PositionId, r.EffectiveDate));
        await db.SaveChangesAsync(ct); return Result.Success();
    }
}

public sealed record ChangeEmployeeCompensationCommand(Guid EmployeeId, decimal MonthlySalary, string CurrencyCode,
    DateOnly EffectiveDate, string Reason) : ICommand;
public sealed class ChangeEmployeeCompensationValidator : AbstractValidator<ChangeEmployeeCompensationCommand>
{
    public ChangeEmployeeCompensationValidator() { RuleFor(x => x.EmployeeId).NotEmpty(); RuleFor(x => x.MonthlySalary).GreaterThanOrEqualTo(0);
        RuleFor(x => x.CurrencyCode).Length(3); RuleFor(x => x.EffectiveDate).NotEmpty(); RuleFor(x => x.Reason).NotEmpty().MaximumLength(500); }
}
public sealed class ChangeEmployeeCompensationHandler(IHrDbContext db, ITenantContext tenant)
    : IRequestHandler<ChangeEmployeeCompensationCommand, Result>
{
    public async Task<Result> Handle(ChangeEmployeeCompensationCommand r, CancellationToken ct)
    {
        var employee = await db.Employees.FirstOrDefaultAsync(x => x.Id == r.EmployeeId, ct);
        if (employee is null) return Error.NotFound("hr.employee.not_found", "Employee not found.");
        if (employee.Status == EmployeeStatus.Terminated || r.EffectiveDate < employee.HireDate) return Error.Validation("hr.employee.salary_date", "Salary changes must be effective on or after hire date and before termination.");
        var latestSalary = await db.CompensationHistory.Where(x => x.EmployeeId == employee.Id)
            .OrderByDescending(x => x.EffectiveDate).Select(x => (DateOnly?)x.EffectiveDate).FirstOrDefaultAsync(ct);
        if (latestSalary.HasValue && r.EffectiveDate < latestSalary.Value)
            return Error.Validation("hr.employee.salary_order", "A salary change cannot be backdated before the most recent compensation record.");
        var oldSalary = employee.BaseMonthlySalary; var result = employee.ChangeSalary(r.MonthlySalary); if (result.IsFailure) return result;
        db.CompensationHistory.Add(CompensationHistory.Record(tenant.TenantId, employee.Id, r.MonthlySalary, r.CurrencyCode, r.EffectiveDate, r.Reason));
        db.StageIntegrationEvent(new EmployeeCompensationChanged(tenant.TenantId, employee.Id, employee.EmpCode, oldSalary, employee.BaseMonthlySalary, r.CurrencyCode, r.EffectiveDate));
        await db.SaveChangesAsync(ct); return Result.Success();
    }
}

public sealed record TerminateEmployeeCommand(Guid EmployeeId, DateOnly TerminationDate, string Reason) : ICommand;
public sealed class TerminateEmployeeValidator : AbstractValidator<TerminateEmployeeCommand>
{
    public TerminateEmployeeValidator() { RuleFor(x => x.EmployeeId).NotEmpty(); RuleFor(x => x.TerminationDate).NotEmpty(); RuleFor(x => x.Reason).NotEmpty().MaximumLength(500); }
}
public sealed class TerminateEmployeeHandler(IHrDbContext db, ITenantContext tenant)
    : IRequestHandler<TerminateEmployeeCommand, Result>
{
    public async Task<Result> Handle(TerminateEmployeeCommand r, CancellationToken ct)
    {
        var employee = await db.Employees.FirstOrDefaultAsync(x => x.Id == r.EmployeeId, ct);
        if (employee is null) return Error.NotFound("hr.employee.not_found", "Employee not found.");
        var oldOrg = employee.OrganizationId; var oldUnit = employee.OrganizationUnitId; var oldPosition = employee.PositionId;
        var terminated = employee.Terminate(r.TerminationDate, r.Reason); if (terminated.IsFailure) return terminated;
        if (oldPosition is { } positionId)
        {
            var position = await db.Positions.FirstOrDefaultAsync(x => x.Id == positionId, ct);
            if (position is not null) position.AdjustOccupiedHeadcount(-1);
        }
        db.EmploymentHistory.Add(EmploymentHistory.Record(tenant.TenantId, employee.Id, oldOrg, oldUnit, oldPosition,
            null, null, null, EmploymentChangeType.Terminated, r.TerminationDate, r.Reason, employee.EmploymentType));
        db.StageIntegrationEvent(new EmployeeTerminated(tenant.TenantId, employee.Id, employee.EmpCode, r.TerminationDate));
        await db.SaveChangesAsync(ct); return Result.Success();
    }
}

public sealed record AddQualificationCommand(Guid EmployeeId, string QualificationType, string Institution, string Award,
    DateOnly? DateAwarded, DateOnly? ExpiresOn, string Reference) : ICommand;
public sealed class AddQualificationValidator : AbstractValidator<AddQualificationCommand>
{
    public AddQualificationValidator() { RuleFor(x => x.EmployeeId).NotEmpty(); RuleFor(x => x.QualificationType).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Institution).NotEmpty().MaximumLength(200); RuleFor(x => x.Award).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Reference).MaximumLength(100); RuleFor(x => x.ExpiresOn).Must((x, end) => !end.HasValue || !x.DateAwarded.HasValue || end >= x.DateAwarded); }
}
public sealed class AddQualificationHandler(IHrDbContext db, ITenantContext tenant) : IRequestHandler<AddQualificationCommand, Result>
{
    public async Task<Result> Handle(AddQualificationCommand r, CancellationToken ct)
    {
        if (!await db.Employees.AnyAsync(x => x.Id == r.EmployeeId, ct)) return Error.NotFound("hr.employee.not_found", "Employee not found.");
        db.EmployeeQualifications.Add(EmployeeQualification.Create(tenant.TenantId, r.EmployeeId, r.QualificationType, r.Institution,
            r.Award, r.DateAwarded, r.ExpiresOn, r.Reference)); await db.SaveChangesAsync(ct); return Result.Success();
    }
}

public sealed record AddWorkExperienceCommand(Guid EmployeeId, string Employer, string JobTitle, DateOnly StartDate, DateOnly? EndDate, string Description) : ICommand;
public sealed class AddWorkExperienceValidator : AbstractValidator<AddWorkExperienceCommand>
{
    public AddWorkExperienceValidator() { RuleFor(x => x.EmployeeId).NotEmpty(); RuleFor(x => x.Employer).NotEmpty().MaximumLength(200);
        RuleFor(x => x.JobTitle).NotEmpty().MaximumLength(150); RuleFor(x => x.StartDate).NotEmpty(); RuleFor(x => x.Description).MaximumLength(2000);
        RuleFor(x => x.EndDate).Must((x, end) => !end.HasValue || end >= x.StartDate); }
}
public sealed class AddWorkExperienceHandler(IHrDbContext db, ITenantContext tenant) : IRequestHandler<AddWorkExperienceCommand, Result>
{
    public async Task<Result> Handle(AddWorkExperienceCommand r, CancellationToken ct)
    {
        if (!await db.Employees.AnyAsync(x => x.Id == r.EmployeeId, ct)) return Error.NotFound("hr.employee.not_found", "Employee not found.");
        db.EmployeeWorkExperiences.Add(EmployeeWorkExperience.Create(tenant.TenantId, r.EmployeeId, r.Employer, r.JobTitle, r.StartDate, r.EndDate, r.Description));
        await db.SaveChangesAsync(ct); return Result.Success();
    }
}

public sealed record AddEmergencyContactCommand(Guid EmployeeId, string Name, string Relationship, string Phone, string Email) : ICommand;
public sealed class AddEmergencyContactValidator : AbstractValidator<AddEmergencyContactCommand>
{
    public AddEmergencyContactValidator() { RuleFor(x => x.EmployeeId).NotEmpty(); RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Relationship).NotEmpty().MaximumLength(80); RuleFor(x => x.Phone).NotEmpty().MaximumLength(40); RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email)); }
}
public sealed class AddEmergencyContactHandler(IHrDbContext db, ITenantContext tenant) : IRequestHandler<AddEmergencyContactCommand, Result>
{
    public async Task<Result> Handle(AddEmergencyContactCommand r, CancellationToken ct)
    {
        if (!await db.Employees.AnyAsync(x => x.Id == r.EmployeeId, ct)) return Error.NotFound("hr.employee.not_found", "Employee not found.");
        db.EmployeeEmergencyContacts.Add(EmployeeEmergencyContact.Create(tenant.TenantId, r.EmployeeId, r.Name, r.Relationship, r.Phone, r.Email));
        await db.SaveChangesAsync(ct); return Result.Success();
    }
}

public sealed record RegisterEmployeeDocumentCommand(Guid EmployeeId, string DocumentType, string FileName, string StorageKey, DateOnly? ExpiresOn) : ICommand;
public sealed class RegisterEmployeeDocumentValidator : AbstractValidator<RegisterEmployeeDocumentCommand>
{
    public RegisterEmployeeDocumentValidator() { RuleFor(x => x.EmployeeId).NotEmpty(); RuleFor(x => x.DocumentType).NotEmpty().MaximumLength(50);
        RuleFor(x => x.FileName).NotEmpty().MaximumLength(260); RuleFor(x => x.StorageKey).NotEmpty().MaximumLength(500); }
}
public sealed class RegisterEmployeeDocumentHandler(IHrDbContext db, ITenantContext tenant) : IRequestHandler<RegisterEmployeeDocumentCommand, Result>
{
    public async Task<Result> Handle(RegisterEmployeeDocumentCommand r, CancellationToken ct)
    {
        if (!await db.Employees.AnyAsync(x => x.Id == r.EmployeeId, ct)) return Error.NotFound("hr.employee.not_found", "Employee not found.");
        db.EmployeeDocuments.Add(EmployeeDocument.Register(tenant.TenantId, r.EmployeeId, r.DocumentType, r.FileName, r.StorageKey, r.ExpiresOn));
        await db.SaveChangesAsync(ct); return Result.Success();
    }
}

public sealed record AddEmployeeContractCommand(Guid EmployeeId, string ContractNumber, string ContractType,
    DateOnly StartDate, DateOnly? EndDate, string DocumentStorageKey) : ICommand;
public sealed class AddEmployeeContractValidator : AbstractValidator<AddEmployeeContractCommand>
{
    public AddEmployeeContractValidator() { RuleFor(x => x.EmployeeId).NotEmpty(); RuleFor(x => x.ContractNumber).NotEmpty().MaximumLength(80);
        RuleFor(x => x.ContractType).NotEmpty().MaximumLength(50); RuleFor(x => x.StartDate).NotEmpty(); RuleFor(x => x.DocumentStorageKey).MaximumLength(500);
        RuleFor(x => x.EndDate).Must((x, end) => !end.HasValue || end >= x.StartDate); }
}
public sealed class AddEmployeeContractHandler(IHrDbContext db, ITenantContext tenant) : IRequestHandler<AddEmployeeContractCommand, Result>
{
    public async Task<Result> Handle(AddEmployeeContractCommand r, CancellationToken ct)
    {
        if (!await db.Employees.AnyAsync(x => x.Id == r.EmployeeId, ct)) return Error.NotFound("hr.employee.not_found", "Employee not found.");
        if (await db.EmployeeContracts.AnyAsync(x => x.ContractNumber == r.ContractNumber.Trim(), ct))
            return Error.Conflict("hr.contract.duplicate", $"Contract number '{r.ContractNumber.Trim()}' already exists.");
        db.EmployeeContracts.Add(EmployeeContract.Create(tenant.TenantId, r.EmployeeId, r.ContractNumber, r.ContractType,
            r.StartDate, r.EndDate, r.DocumentStorageKey)); await db.SaveChangesAsync(ct); return Result.Success();
    }
}

public sealed record AddDisciplinaryActionCommand(Guid EmployeeId, string ActionType, string Description, DateOnly DecisionDate,
    DateOnly? ReviewDate, string Outcome) : ICommand;
public sealed class AddDisciplinaryActionValidator : AbstractValidator<AddDisciplinaryActionCommand>
{
    public AddDisciplinaryActionValidator() { RuleFor(x => x.EmployeeId).NotEmpty(); RuleFor(x => x.ActionType).NotEmpty().MaximumLength(80);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(2000); RuleFor(x => x.DecisionDate).NotEmpty();
        RuleFor(x => x.ReviewDate).Must((x, date) => !date.HasValue || date >= x.DecisionDate); RuleFor(x => x.Outcome).MaximumLength(1000); }
}
public sealed class AddDisciplinaryActionHandler(IHrDbContext db, ITenantContext tenant) : IRequestHandler<AddDisciplinaryActionCommand, Result>
{
    public async Task<Result> Handle(AddDisciplinaryActionCommand r, CancellationToken ct)
    {
        if (!await db.Employees.AnyAsync(x => x.Id == r.EmployeeId, ct)) return Error.NotFound("hr.employee.not_found", "Employee not found.");
        db.EmployeeDisciplinaryActions.Add(EmployeeDisciplinaryAction.Record(tenant.TenantId, r.EmployeeId, r.ActionType,
            r.Description, r.DecisionDate, r.ReviewDate, r.Outcome)); await db.SaveChangesAsync(ct); return Result.Success();
    }
}
