using ERP.SharedKernel.Messaging;

namespace ERP.Modules.HR.Contracts.Events;

public sealed record EmployeeOnboarded(
    Guid TenantId,
    Guid EmployeeId,
    string EmpCode,
    string FullName)
    : IntegrationEvent(TenantId, "hr", "employee-onboarded");

public sealed record EmployeeAssignmentChanged(Guid TenantId, Guid EmployeeId, string EmpCode,
    Guid OrganizationId, Guid OrganizationUnitId, Guid PositionId, DateOnly EffectiveDate)
    : IntegrationEvent(TenantId, "hr", "employee-assignment-changed");

public sealed record EmployeeCompensationChanged(Guid TenantId, Guid EmployeeId, string EmpCode,
    decimal PreviousMonthlySalary, decimal MonthlySalary, string CurrencyCode, DateOnly EffectiveDate)
    : IntegrationEvent(TenantId, "hr", "employee-compensation-changed");

public sealed record EmployeeTerminated(Guid TenantId, Guid EmployeeId, string EmpCode, DateOnly TerminationDate)
    : IntegrationEvent(TenantId, "hr", "employee-terminated");

public sealed record PayrollRunFinalized(
    Guid TenantId,
    Guid PayrollRunId,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    decimal TotalGross,
    decimal TotalNet)
    : IntegrationEvent(TenantId, "hr", "payroll-run-finalized");
