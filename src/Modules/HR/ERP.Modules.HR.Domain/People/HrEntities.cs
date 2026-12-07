using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.HR.Domain.People;

public enum EmployeeStatus { Active = 1, OnLeave = 2, Terminated = 3 }
public enum LeaveStatus { Pending = 0, Approved = 1, Rejected = 2 }
public enum PayrollStatus { Draft = 0, Finalized = 1 }
public enum OrganizationUnitType { Department = 1, Division = 2, Section = 3, Team = 4 }
public enum EmploymentType { FullTime = 1, PartTime = 2, FixedTerm = 3, Casual = 4, Consultant = 5 }
public enum EmploymentChangeType { Onboarded = 1, Transferred = 2, Promoted = 3, PositionChanged = 4, Terminated = 5 }

/// <summary>A tenant-owned legal or operating organization represented in the shared ERP org master.</summary>
public sealed class Organization : AggregateRoot, IAuditable
{
    private Organization() { }
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string CurrencyCode { get; private set; } = "ETB";
    public bool IsActive { get; private set; } = true;

    public static Result<Organization> Create(Guid tenantId, string code, string name, string currencyCode = "ETB")
    {
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(currencyCode))
            return Error.Validation("hr.organization.required", "Organization code, name, and currency are required.");
        return new Organization
        {
            Code = code.Trim().ToUpperInvariant(), Name = name.Trim(),
            CurrencyCode = currencyCode.Trim().ToUpperInvariant()
        }.WithTenant(tenantId);
    }

    public Result Update(string name, string currencyCode, bool isActive)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(currencyCode))
            return Error.Validation("hr.organization.required", "Organization name and currency are required.");
        Name = name.Trim(); CurrencyCode = currencyCode.Trim().ToUpperInvariant(); IsActive = isActive;
        return Result.Success();
    }
}

/// <summary>Effective-dated node in an organization hierarchy; unit IDs are stable for cross-module references.</summary>
public sealed class OrganizationUnit : AggregateRoot, IAuditable
{
    private OrganizationUnit() { }
    public Guid OrganizationId { get; private set; }
    public Guid? ParentUnitId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public OrganizationUnitType Type { get; private set; }
    public DateOnly EffectiveFrom { get; private set; }
    public DateOnly? EffectiveTo { get; private set; }
    public bool IsActive { get; private set; } = true;

    public static Result<OrganizationUnit> Create(Guid tenantId, Guid organizationId, Guid? parentUnitId,
        string code, string name, OrganizationUnitType type, DateOnly effectiveFrom, DateOnly? effectiveTo)
    {
        if (organizationId == Guid.Empty || string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name) ||
            !Enum.IsDefined(type) || (effectiveTo.HasValue && effectiveTo < effectiveFrom) || parentUnitId == Guid.Empty)
            return Error.Validation("hr.org_unit.invalid", "Provide an organization, code, name, valid unit type, and valid effective dates.");
        var unit = new OrganizationUnit { OrganizationId = organizationId, ParentUnitId = parentUnitId,
            Code = code.Trim().ToUpperInvariant(), Name = name.Trim(), Type = type,
            EffectiveFrom = effectiveFrom, EffectiveTo = effectiveTo };
        unit.AssignTenant(tenantId);
        return unit;
    }

    public Result Restructure(Guid? parentUnitId, string name, OrganizationUnitType type, DateOnly effectiveFrom, DateOnly? effectiveTo)
    {
        if (parentUnitId == Id || string.IsNullOrWhiteSpace(name) || !Enum.IsDefined(type) ||
            (effectiveTo.HasValue && effectiveTo < effectiveFrom))
            return Error.Validation("hr.org_unit.invalid", "The parent, name, type, or effective dates are invalid.");
        ParentUnitId = parentUnitId; Name = name.Trim(); Type = type; EffectiveFrom = effectiveFrom; EffectiveTo = effectiveTo;
        return Result.Success();
    }
}

/// <summary>Immutable record of an organization tree change, including the effective business date.</summary>
public sealed class OrganizationStructureChange : AggregateRoot, IAuditable
{
    private OrganizationStructureChange() { }
    public Guid OrganizationId { get; private set; }
    public Guid UnitId { get; private set; }
    public Guid? PreviousParentUnitId { get; private set; }
    public Guid? NewParentUnitId { get; private set; }
    public string PreviousName { get; private set; } = string.Empty;
    public string NewName { get; private set; } = string.Empty;
    public DateOnly EffectiveDate { get; private set; }
    public string Reason { get; private set; } = string.Empty;

    public static OrganizationStructureChange Record(Guid tenantId, Guid orgId, Guid unitId, Guid? oldParent,
        Guid? newParent, string oldName, string newName, DateOnly effectiveDate, string reason)
    {
        var change = new OrganizationStructureChange { OrganizationId = orgId, UnitId = unitId,
            PreviousParentUnitId = oldParent, NewParentUnitId = newParent, PreviousName = oldName,
            NewName = newName, EffectiveDate = effectiveDate, Reason = reason.Trim() };
        change.AssignTenant(tenantId);
        return change;
    }
}

public sealed class JobGrade : AggregateRoot, IAuditable
{
    private JobGrade() { }
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public decimal MinimumSalary { get; private set; }
    public decimal MaximumSalary { get; private set; }
    public string CurrencyCode { get; private set; } = "ETB";
    public bool IsActive { get; private set; } = true;
    public static Result<JobGrade> Create(Guid tenantId, string code, string name, decimal min, decimal max, string currency)
    {
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name) || min < 0 || max < min || string.IsNullOrWhiteSpace(currency))
            return Error.Validation("hr.grade.invalid", "Enter a code, name, non-negative salary range, and currency; maximum must be at least minimum.");
        var grade = new JobGrade { Code = code.Trim().ToUpperInvariant(), Name = name.Trim(), MinimumSalary = min,
            MaximumSalary = max, CurrencyCode = currency.Trim().ToUpperInvariant() };
        grade.AssignTenant(tenantId);
        return grade;
    }
}

public sealed class Position : AggregateRoot, IAuditable
{
    private Position() { }
    public Guid OrganizationId { get; private set; }
    public Guid OrganizationUnitId { get; private set; }
    public Guid? JobGradeId { get; private set; }
    public Guid? ReportsToPositionId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string Requirements { get; private set; } = string.Empty;
    public string Responsibilities { get; private set; } = string.Empty;
    public int ApprovedHeadcount { get; private set; }
    public int OccupiedHeadcount { get; private set; }
    public DateOnly EffectiveFrom { get; private set; }
    public DateOnly? EffectiveTo { get; private set; }
    public bool IsActive { get; private set; } = true;
    public Result AdjustOccupiedHeadcount(int delta)
    {
        var updated = OccupiedHeadcount + delta;
        if (updated < 0 || updated > ApprovedHeadcount)
            return Error.Conflict("hr.position.capacity", "Position occupied headcount cannot exceed approved headcount or fall below zero.");
        OccupiedHeadcount = updated;
        return Result.Success();
    }
    public static Result<Position> Create(Guid tenantId, Guid orgId, Guid unitId, Guid? gradeId, Guid? reportsTo,
        string code, string title, string requirements, string responsibilities, int approved, DateOnly from, DateOnly? to)
    {
        if (orgId == Guid.Empty || unitId == Guid.Empty || string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(title) ||
            approved < 1 || from == default || (to.HasValue && to < from) || reportsTo == Guid.Empty)
            return Error.Validation("hr.position.invalid", "Provide a valid organization, unit, code, title, positive approved headcount, and effective dates.");
        var position = new Position { OrganizationId = orgId, OrganizationUnitId = unitId, JobGradeId = gradeId,
            ReportsToPositionId = reportsTo, Code = code.Trim().ToUpperInvariant(), Title = title.Trim(),
            Requirements = requirements.Trim(), Responsibilities = responsibilities.Trim(), ApprovedHeadcount = approved,
            EffectiveFrom = from, EffectiveTo = to };
        position.AssignTenant(tenantId);
        return position;
    }
}

internal static class HrTenantResultExtensions
{
    public static Result<T> WithTenant<T>(this T entity, Guid tenantId) where T : AggregateRoot
    {
        entity.AssignTenant(tenantId);
        return entity;
    }
}

public sealed class Department : AggregateRoot, IAuditable
{
    private Department() { }
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;

    public static Result<Department> Create(Guid tenantId, string code, string name)
    {
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
            return Error.Validation("hr.dept.invalid", "Department code and name are required.");

        var d = new Department { Code = code.Trim().ToUpperInvariant(), Name = name.Trim() };
        d.AssignTenant(tenantId);
        return d;
    }
}

public sealed class Employee : AggregateRoot, IAuditable
{
    private Employee() { }

    public string EmpCode { get; private set; } = string.Empty;
    public string FullName { get; private set; } = string.Empty;
    public string Email { get; private set; } = string.Empty;
    public string? IdentityUserId { get; private set; }
    public Guid? DepartmentId { get; private set; }
    public Guid? OrganizationId { get; private set; }
    public Guid? OrganizationUnitId { get; private set; }
    public Guid? PositionId { get; private set; }
    public string Phone { get; private set; } = string.Empty;
    public DateOnly? DateOfBirth { get; private set; }
    public string Gender { get; private set; } = string.Empty;
    public string Address { get; private set; } = string.Empty;
    public EmploymentType EmploymentType { get; private set; } = EmploymentType.FullTime;
    public DateOnly? TerminationDate { get; private set; }
    public string TerminationReason { get; private set; } = string.Empty;
    public decimal BaseMonthlySalary { get; private set; }
    public DateOnly HireDate { get; private set; }
    public EmployeeStatus Status { get; private set; } = EmployeeStatus.Active;

    public static Result<Employee> Onboard(
        Guid tenantId,
        string empCode,
        string fullName,
        string email,
        decimal baseMonthlySalary,
        DateOnly hireDate,
        Guid? departmentId = null,
        Guid? organizationId = null,
        Guid? organizationUnitId = null,
        Guid? positionId = null,
        string phone = "",
        DateOnly? dateOfBirth = null,
        string gender = "",
        string address = "",
        EmploymentType employmentType = EmploymentType.FullTime)
    {
        if (string.IsNullOrWhiteSpace(empCode) || string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(email))
            return Error.Validation("hr.employee.invalid", "Employee code, full name, and email are required.");
        if (baseMonthlySalary < 0m)
            return Error.Validation("hr.employee.salary_negative", "Base salary cannot be negative.");
        if (hireDate == default || (dateOfBirth.HasValue && dateOfBirth >= hireDate) || !Enum.IsDefined(employmentType) ||
            (positionId.HasValue && (!organizationId.HasValue || !organizationUnitId.HasValue)))
            return Error.Validation("hr.employee.profile_invalid", "Hire date, date of birth, employment type, or organization assignment is invalid.");

        var e = new Employee
        {
            EmpCode = empCode.Trim().ToUpperInvariant(),
            FullName = fullName.Trim(),
            Email = email.Trim().ToLowerInvariant(),
            DepartmentId = departmentId,
            OrganizationId = organizationId,
            OrganizationUnitId = organizationUnitId,
            PositionId = positionId,
            Phone = phone.Trim(),
            DateOfBirth = dateOfBirth,
            Gender = gender.Trim(),
            Address = address.Trim(),
            EmploymentType = employmentType,
            BaseMonthlySalary = decimal.Round(baseMonthlySalary, 4),
            HireDate = hireDate,
            Status = EmployeeStatus.Active
        };
        e.AssignTenant(tenantId);
        return e;
    }

    public Result UpdatePersonalDetails(string fullName, string email, string phone, DateOnly? dateOfBirth, string gender, string address)
    {
        if (string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(email) ||
            (dateOfBirth.HasValue && dateOfBirth >= HireDate))
            return Error.Validation("hr.employee.profile_invalid", "Provide a name, email, and a date of birth before the hire date.");
        FullName = fullName.Trim(); Email = email.Trim().ToLowerInvariant(); Phone = phone.Trim();
        DateOfBirth = dateOfBirth; Gender = gender.Trim(); Address = address.Trim();
        return Result.Success();
    }

    public Result LinkIdentityUser(string? identityUserId)
    {
        if (string.IsNullOrWhiteSpace(identityUserId) || identityUserId.Length > 200)
            return Error.Validation("hr.employee.identity_link_invalid", "A valid identity user ID is required.");
        IdentityUserId = identityUserId.Trim();
        return Result.Success();
    }

    public Result ChangeAssignment(Guid organizationId, Guid organizationUnitId, Guid positionId, EmploymentType employmentType)
    {
        if (organizationId == Guid.Empty || organizationUnitId == Guid.Empty || positionId == Guid.Empty || !Enum.IsDefined(employmentType))
            return Error.Validation("hr.employee.assignment_invalid", "Organization, unit, position, and employment type are required.");
        OrganizationId = organizationId; OrganizationUnitId = organizationUnitId; PositionId = positionId; EmploymentType = employmentType;
        DepartmentId = null;
        return Result.Success();
    }

    public Result ChangeSalary(decimal salary)
    {
        if (salary < 0m) return Error.Validation("hr.employee.salary_negative", "Base salary cannot be negative.");
        BaseMonthlySalary = decimal.Round(salary, 4);
        return Result.Success();
    }

    public Result Terminate(DateOnly terminationDate, string reason)
    {
        if (Status == EmployeeStatus.Terminated) return Error.Conflict("hr.employee.already_terminated", "Employee is already terminated.");
        if (terminationDate < HireDate || string.IsNullOrWhiteSpace(reason))
            return Error.Validation("hr.employee.termination_invalid", "Termination date must be on or after hire date and a reason is required.");
        Status = EmployeeStatus.Terminated; TerminationDate = terminationDate; TerminationReason = reason.Trim();
        return Result.Success();
    }
}

public sealed class EmploymentHistory : AggregateRoot, IAuditable
{
    private EmploymentHistory() { }
    public Guid EmployeeId { get; private set; }
    public Guid? OrganizationId { get; private set; }
    public Guid? OrganizationUnitId { get; private set; }
    public Guid? PositionId { get; private set; }
    public Guid? PreviousOrganizationId { get; private set; }
    public Guid? PreviousOrganizationUnitId { get; private set; }
    public Guid? PreviousPositionId { get; private set; }
    public EmploymentChangeType ChangeType { get; private set; }
    public DateOnly EffectiveDate { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public string EmploymentType { get; private set; } = string.Empty;
    public static EmploymentHistory Record(Guid tenantId, Guid employeeId, Guid? previousOrgId, Guid? previousUnitId, Guid? previousPositionId,
        Guid? orgId, Guid? unitId, Guid? positionId,
        EmploymentChangeType changeType, DateOnly effectiveDate, string reason, EmploymentType employmentType)
    {
        var entry = new EmploymentHistory { EmployeeId = employeeId, PreviousOrganizationId = previousOrgId,
            PreviousOrganizationUnitId = previousUnitId, PreviousPositionId = previousPositionId,
            OrganizationId = orgId, OrganizationUnitId = unitId,
            PositionId = positionId, ChangeType = changeType, EffectiveDate = effectiveDate, Reason = reason.Trim(),
            EmploymentType = employmentType.ToString() };
        entry.AssignTenant(tenantId); return entry;
    }
}

public sealed class CompensationHistory : AggregateRoot, IAuditable
{
    private CompensationHistory() { }
    public Guid EmployeeId { get; private set; }
    public decimal MonthlySalary { get; private set; }
    public string CurrencyCode { get; private set; } = "ETB";
    public DateOnly EffectiveDate { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public static CompensationHistory Record(Guid tenantId, Guid employeeId, decimal salary, string currency, DateOnly date, string reason)
    {
        var entry = new CompensationHistory { EmployeeId = employeeId, MonthlySalary = decimal.Round(salary, 4),
            CurrencyCode = currency.Trim().ToUpperInvariant(), EffectiveDate = date, Reason = reason.Trim() };
        entry.AssignTenant(tenantId); return entry;
    }
}

public sealed class EmployeeQualification : AggregateRoot, IAuditable
{
    private EmployeeQualification() { }
    public Guid EmployeeId { get; private set; }
    public string QualificationType { get; private set; } = string.Empty;
    public string Institution { get; private set; } = string.Empty;
    public string Award { get; private set; } = string.Empty;
    public DateOnly? DateAwarded { get; private set; }
    public DateOnly? ExpiresOn { get; private set; }
    public string Reference { get; private set; } = string.Empty;
    public static EmployeeQualification Create(Guid tenantId, Guid employeeId, string type, string institution,
        string award, DateOnly? dateAwarded, DateOnly? expiresOn, string reference)
    {
        var item = new EmployeeQualification { EmployeeId = employeeId, QualificationType = type.Trim(), Institution = institution.Trim(),
            Award = award.Trim(), DateAwarded = dateAwarded, ExpiresOn = expiresOn, Reference = reference.Trim() };
        item.AssignTenant(tenantId); return item;
    }
}

public sealed class EmployeeWorkExperience : AggregateRoot, IAuditable
{
    private EmployeeWorkExperience() { }
    public Guid EmployeeId { get; private set; }
    public string Employer { get; private set; } = string.Empty;
    public string JobTitle { get; private set; } = string.Empty;
    public DateOnly StartDate { get; private set; }
    public DateOnly? EndDate { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public static EmployeeWorkExperience Create(Guid tenantId, Guid employeeId, string employer, string title,
        DateOnly start, DateOnly? end, string description)
    {
        var item = new EmployeeWorkExperience { EmployeeId = employeeId, Employer = employer.Trim(), JobTitle = title.Trim(),
            StartDate = start, EndDate = end, Description = description.Trim() };
        item.AssignTenant(tenantId); return item;
    }
}

public sealed class EmployeeEmergencyContact : AggregateRoot, IAuditable
{
    private EmployeeEmergencyContact() { }
    public Guid EmployeeId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Relationship { get; private set; } = string.Empty;
    public string Phone { get; private set; } = string.Empty;
    public string Email { get; private set; } = string.Empty;
    public static EmployeeEmergencyContact Create(Guid tenantId, Guid employeeId, string name, string relationship, string phone, string email)
    {
        var item = new EmployeeEmergencyContact { EmployeeId = employeeId, Name = name.Trim(), Relationship = relationship.Trim(),
            Phone = phone.Trim(), Email = email.Trim() };
        item.AssignTenant(tenantId); return item;
    }
}

public sealed class EmployeeDocument : AggregateRoot, IAuditable
{
    private EmployeeDocument() { }
    public Guid EmployeeId { get; private set; }
    public string DocumentType { get; private set; } = string.Empty;
    public string FileName { get; private set; } = string.Empty;
    public string StorageKey { get; private set; } = string.Empty;
    public DateOnly? ExpiresOn { get; private set; }
    public static EmployeeDocument Register(Guid tenantId, Guid employeeId, string type, string fileName, string storageKey, DateOnly? expiresOn)
    {
        var item = new EmployeeDocument { EmployeeId = employeeId, DocumentType = type.Trim(), FileName = fileName.Trim(),
            StorageKey = storageKey.Trim(), ExpiresOn = expiresOn };
        item.AssignTenant(tenantId); return item;
    }
}

public sealed class EmployeeContract : AggregateRoot, IAuditable
{
    private EmployeeContract() { }
    public Guid EmployeeId { get; private set; }
    public string ContractNumber { get; private set; } = string.Empty;
    public string ContractType { get; private set; } = string.Empty;
    public DateOnly StartDate { get; private set; }
    public DateOnly? EndDate { get; private set; }
    public string DocumentStorageKey { get; private set; } = string.Empty;
    public static EmployeeContract Create(Guid tenantId, Guid employeeId, string number, string type,
        DateOnly start, DateOnly? end, string storageKey)
    {
        var item = new EmployeeContract { EmployeeId = employeeId, ContractNumber = number.Trim(), ContractType = type.Trim(),
            StartDate = start, EndDate = end, DocumentStorageKey = storageKey.Trim() };
        item.AssignTenant(tenantId); return item;
    }
}

public sealed class EmployeeDisciplinaryAction : AggregateRoot, IAuditable
{
    private EmployeeDisciplinaryAction() { }
    public Guid EmployeeId { get; private set; }
    public string ActionType { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public DateOnly DecisionDate { get; private set; }
    public DateOnly? ReviewDate { get; private set; }
    public string Outcome { get; private set; } = string.Empty;
    public static EmployeeDisciplinaryAction Record(Guid tenantId, Guid employeeId, string type, string description,
        DateOnly decisionDate, DateOnly? reviewDate, string outcome)
    {
        var item = new EmployeeDisciplinaryAction { EmployeeId = employeeId, ActionType = type.Trim(), Description = description.Trim(),
            DecisionDate = decisionDate, ReviewDate = reviewDate, Outcome = outcome.Trim() };
        item.AssignTenant(tenantId); return item;
    }
}

public sealed class LeaveRequest : AggregateRoot, IAuditable
{
    private LeaveRequest() { }

    public Guid EmployeeId { get; private set; }
    public string LeaveType { get; private set; } = "Annual";
    public DateOnly StartDate { get; private set; }
    public DateOnly EndDate { get; private set; }
    public LeaveStatus Status { get; private set; } = LeaveStatus.Pending;

    public static Result<LeaveRequest> Submit(Guid tenantId, Guid employeeId, string leaveType, DateOnly startDate, DateOnly endDate)
    {
        if (employeeId == Guid.Empty || endDate < startDate)
            return Error.Validation("hr.leave.invalid", "Valid employee and date range are required.");

        var l = new LeaveRequest
        {
            EmployeeId = employeeId,
            LeaveType = string.IsNullOrWhiteSpace(leaveType) ? "Annual" : leaveType.Trim(),
            StartDate = startDate,
            EndDate = endDate,
            Status = LeaveStatus.Pending
        };
        l.AssignTenant(tenantId);
        return l;
    }

    public Result Approve()
    {
        if (Status != LeaveStatus.Pending) return Error.Conflict("hr.leave.not_pending", "Leave request is already decided.");
        Status = LeaveStatus.Approved;
        return Result.Success();
    }

    public Result Reject()
    {
        if (Status != LeaveStatus.Pending) return Error.Conflict("hr.leave.not_pending", "Leave request is already decided.");
        Status = LeaveStatus.Rejected;
        return Result.Success();
    }
}

public sealed class Payslip : Entity
{
    private Payslip() { }

    internal Payslip(Guid payrollRunId, Guid employeeId, string employeeName, decimal grossPay, decimal deductions)
    {
        PayrollRunId = payrollRunId;
        EmployeeId = employeeId;
        EmployeeName = employeeName;
        GrossPay = decimal.Round(grossPay, 4);
        Deductions = decimal.Round(deductions, 4);
        NetPay = GrossPay - Deductions;
    }

    public Guid PayrollRunId { get; private set; }
    public Guid EmployeeId { get; private set; }
    public string EmployeeName { get; private set; } = string.Empty;
    public decimal GrossPay { get; private set; }
    public decimal Deductions { get; private set; }
    public decimal NetPay { get; private set; }
}

public sealed class PayrollRun : AggregateRoot, IAuditable
{
    private readonly List<Payslip> _payslips = [];
    private PayrollRun() { }

    public string RunNumber { get; private set; } = string.Empty;
    public DateOnly PeriodStart { get; private set; }
    public DateOnly PeriodEnd { get; private set; }
    public PayrollStatus Status { get; private set; } = PayrollStatus.Finalized;
    public decimal TotalGross => _payslips.Sum(p => p.GrossPay);
    public decimal TotalNet => _payslips.Sum(p => p.NetPay);
    public IReadOnlyCollection<Payslip> Payslips => _payslips.AsReadOnly();

    public static PayrollRun Execute(
        Guid tenantId,
        string runNumber,
        DateOnly periodStart,
        DateOnly periodEnd,
        IEnumerable<Employee> activeEmployees,
        decimal taxRate = 0.15m)
    {
        var run = new PayrollRun
        {
            RunNumber = runNumber.Trim().ToUpperInvariant(),
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            Status = PayrollStatus.Finalized
        };
        run.AssignTenant(tenantId);

        foreach (var emp in activeEmployees.Where(e => e.Status == EmployeeStatus.Active))
        {
            var gross = emp.BaseMonthlySalary;
            var deductions = decimal.Round(gross * taxRate, 4, MidpointRounding.AwayFromZero);
            run._payslips.Add(new Payslip(run.Id, emp.Id, emp.FullName, gross, deductions));
        }

        return run;
    }
}
