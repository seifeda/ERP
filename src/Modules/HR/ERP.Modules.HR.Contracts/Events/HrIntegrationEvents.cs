using ERP.SharedKernel.Messaging;

namespace ERP.Modules.HR.Contracts.Events;

public sealed record EmployeeOnboarded(
    Guid TenantId,
    Guid EmployeeId,
    string EmpCode,
    string FullName)
    : IntegrationEvent(TenantId, "hr", "employee-onboarded");

public sealed record PayrollRunFinalized(
    Guid TenantId,
    Guid PayrollRunId,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    decimal TotalGross,
    decimal TotalNet)
    : IntegrationEvent(TenantId, "hr", "payroll-run-finalized");
