using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.HR.Domain.People;

public enum EmployeeStatus { Active = 1, OnLeave = 2, Terminated = 3 }
public enum LeaveStatus { Pending = 0, Approved = 1, Rejected = 2 }
public enum PayrollStatus { Draft = 0, Finalized = 1 }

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
    public Guid? DepartmentId { get; private set; }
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
        Guid? departmentId = null)
    {
        if (string.IsNullOrWhiteSpace(empCode) || string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(email))
            return Error.Validation("hr.employee.invalid", "Employee code, full name, and email are required.");
        if (baseMonthlySalary < 0m)
            return Error.Validation("hr.employee.salary_negative", "Base salary cannot be negative.");

        var e = new Employee
        {
            EmpCode = empCode.Trim().ToUpperInvariant(),
            FullName = fullName.Trim(),
            Email = email.Trim().ToLowerInvariant(),
            DepartmentId = departmentId,
            BaseMonthlySalary = decimal.Round(baseMonthlySalary, 4),
            HireDate = hireDate,
            Status = EmployeeStatus.Active
        };
        e.AssignTenant(tenantId);
        return e;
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
