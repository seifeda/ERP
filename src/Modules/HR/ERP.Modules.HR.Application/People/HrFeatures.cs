using ERP.Modules.HR.Application.Abstractions;
using ERP.Modules.HR.Contracts.Events;
using ERP.Modules.HR.Domain.People;
using ERP.Modules.Identity.Contracts;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using ERP.SharedKernel.Security;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.HR.Application.People;

public sealed record EmployeeDto(Guid Id, string EmpCode, string FullName, string Email, decimal BaseMonthlySalary, DateOnly HireDate,
    EmployeeStatus Status, Guid? OrganizationId = null, Guid? OrganizationUnitId = null, Guid? PositionId = null,
    EmploymentType EmploymentType = EmploymentType.FullTime, string Phone = "", DateOnly? DateOfBirth = null, string Gender = "", string Address = "", string? IdentityUserId = null);
public sealed record LeaveRequestDto(Guid Id, Guid EmployeeId, string EmployeeName, string LeaveType, DateOnly StartDate, DateOnly EndDate, LeaveStatus Status);
public sealed record PayslipDto(Guid Id, Guid EmployeeId, string EmployeeName, decimal GrossPay, decimal Deductions, decimal NetPay);
public sealed record PayrollRunDto(Guid Id, string RunNumber, DateOnly PeriodStart, DateOnly PeriodEnd, PayrollStatus Status, decimal TotalGross, decimal TotalNet, IReadOnlyList<PayslipDto> Payslips);

public sealed record OnboardEmployeeCommand(string EmpCode, string FullName, string Email, decimal BaseMonthlySalary, DateOnly HireDate,
    Guid? OrganizationId = null, Guid? OrganizationUnitId = null, Guid? PositionId = null, EmploymentType EmploymentType = EmploymentType.FullTime,
    string Phone = "", DateOnly? DateOfBirth = null, string Gender = "", string Address = "") : ICommand<EmployeeDto>;
public sealed class OnboardEmployeeValidator : AbstractValidator<OnboardEmployeeCommand>
{
    public OnboardEmployeeValidator()
    {
        RuleFor(x => x.EmpCode).NotEmpty().MaximumLength(32);
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.BaseMonthlySalary).GreaterThanOrEqualTo(0);
        RuleFor(x => x.EmploymentType).IsInEnum();
        RuleFor(x => x.OrganizationId).NotEmpty().When(x => x.PositionId.HasValue || x.OrganizationUnitId.HasValue);
        RuleFor(x => x.OrganizationUnitId).NotEmpty().When(x => x.PositionId.HasValue || x.OrganizationId.HasValue);
        RuleFor(x => x.PositionId).NotEmpty().When(x => x.OrganizationId.HasValue || x.OrganizationUnitId.HasValue);
        RuleFor(x => x.Phone).MaximumLength(40); RuleFor(x => x.Gender).MaximumLength(40); RuleFor(x => x.Address).MaximumLength(500);
    }
}

public sealed class OnboardEmployeeHandler(IHrDbContext db, ITenantContext tenantContext)
    : IRequestHandler<OnboardEmployeeCommand, Result<EmployeeDto>>
{
    public async Task<Result<EmployeeDto>> Handle(OnboardEmployeeCommand request, CancellationToken ct)
    {
        var code = request.EmpCode.Trim().ToUpperInvariant();
        if (await db.Employees.AnyAsync(e => e.EmpCode == code, ct))
            return Error.Conflict("hr.employee.duplicate", $"Employee code '{code}' already exists.");

        if (request.PositionId.HasValue)
        {
            var position = await db.Positions.FirstOrDefaultAsync(x => x.Id == request.PositionId && x.OrganizationId == request.OrganizationId && x.OrganizationUnitId == request.OrganizationUnitId && x.IsActive, ct);
            if (position is null) return Error.Validation("hr.employee.position_invalid", "Selected active position must match the selected organization and unit.");
            if (position.OccupiedHeadcount >= position.ApprovedHeadcount) return Error.Conflict("hr.position.capacity", "Selected position has no approved vacancies.");
        }

        var res = Employee.Onboard(tenantContext.TenantId, code, request.FullName, request.Email, request.BaseMonthlySalary, request.HireDate,
            organizationId: request.OrganizationId, organizationUnitId: request.OrganizationUnitId, positionId: request.PositionId,
            phone: request.Phone, dateOfBirth: request.DateOfBirth, gender: request.Gender, address: request.Address, employmentType: request.EmploymentType);
        if (res.IsFailure) return res.Error;

        var emp = res.Value;
        if (emp.PositionId is { } positionId)
        {
            var position = await db.Positions.FirstAsync(x => x.Id == positionId, ct);
            var capacity = position.AdjustOccupiedHeadcount(1);
            if (capacity.IsFailure) return capacity.Error;
        }
        db.Employees.Add(emp);
        db.EmploymentHistory.Add(EmploymentHistory.Record(tenantContext.TenantId, emp.Id, null, null, null,
            emp.OrganizationId, emp.OrganizationUnitId, emp.PositionId, EmploymentChangeType.Onboarded, emp.HireDate, "Initial hire", emp.EmploymentType));
        var currency = emp.OrganizationId is { } organizationId
            ? await db.Organizations.Where(x => x.Id == organizationId).Select(x => x.CurrencyCode).FirstAsync(ct)
            : "ETB";
        db.CompensationHistory.Add(CompensationHistory.Record(tenantContext.TenantId, emp.Id, emp.BaseMonthlySalary, currency, emp.HireDate, "Initial salary"));
        db.StageIntegrationEvent(new EmployeeOnboarded(tenantContext.TenantId, emp.Id, emp.EmpCode, emp.FullName));
        await db.SaveChangesAsync(ct);

        return new EmployeeDto(emp.Id, emp.EmpCode, emp.FullName, emp.Email, emp.BaseMonthlySalary, emp.HireDate, emp.Status,
            emp.OrganizationId, emp.OrganizationUnitId, emp.PositionId, emp.EmploymentType, emp.Phone, emp.DateOfBirth, emp.Gender, emp.Address, emp.IdentityUserId);
    }
}

public sealed record GetEmployeesQuery : IQuery<IReadOnlyList<EmployeeDto>>;
public sealed class GetEmployeesHandler(IHrDbContext db) : IRequestHandler<GetEmployeesQuery, Result<IReadOnlyList<EmployeeDto>>>
{
    public async Task<Result<IReadOnlyList<EmployeeDto>>> Handle(GetEmployeesQuery request, CancellationToken ct) =>
        await db.Employees.AsNoTracking().OrderBy(e => e.EmpCode)
            .Select(e => new EmployeeDto(e.Id, e.EmpCode, e.FullName, e.Email, e.BaseMonthlySalary, e.HireDate, e.Status,
                e.OrganizationId, e.OrganizationUnitId, e.PositionId, e.EmploymentType, e.Phone, e.DateOfBirth, e.Gender, e.Address, e.IdentityUserId))
            .ToListAsync(ct);
}

public sealed record SubmitLeaveCommand(Guid EmployeeId, string LeaveType, DateOnly StartDate, DateOnly EndDate) : ICommand<LeaveRequestDto>;
public sealed class SubmitLeaveHandler(IHrDbContext db, ITenantContext tenantContext)
    : IRequestHandler<SubmitLeaveCommand, Result<LeaveRequestDto>>
{
    public async Task<Result<LeaveRequestDto>> Handle(SubmitLeaveCommand request, CancellationToken ct)
    {
        var emp = await db.Employees.FirstOrDefaultAsync(e => e.Id == request.EmployeeId, ct);
        if (emp is null) return Error.NotFound("hr.employee.not_found", "Employee not found.");

        var res = LeaveRequest.Submit(tenantContext.TenantId, emp.Id, request.LeaveType, request.StartDate, request.EndDate);
        if (res.IsFailure) return res.Error;

        var l = res.Value;
        db.LeaveRequests.Add(l);
        await db.SaveChangesAsync(ct);
        return new LeaveRequestDto(l.Id, l.EmployeeId, emp.FullName, l.LeaveType, l.StartDate, l.EndDate, l.Status);
    }
}

public sealed record ApproveLeaveCommand(Guid LeaveId) : ICommand;
public sealed class ApproveLeaveHandler(
    IHrDbContext db,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    ITenantAccessContract tenantAccess) : IRequestHandler<ApproveLeaveCommand, Result>
{
    public async Task<Result> Handle(ApproveLeaveCommand request, CancellationToken ct)
    {
        var l = await db.LeaveRequests.FirstOrDefaultAsync(x => x.Id == request.LeaveId, ct);
        if (l is null) return Error.NotFound("hr.leave.not_found", "Leave request not found.");

        var makerCheckerEnabled = await tenantAccess.IsMakerCheckerEnabledAsync(tenantContext.TenantId, ct);
        var dualControl = MakerCheckerPolicy.EnsureDualControl(
            makerCheckerEnabled,
            l.CreatedBy,
            currentUser.UserId,
            "approving");
        if (dualControl.IsFailure) return dualControl;
        var days = l.EndDate.DayNumber - l.StartDate.DayNumber + 1;
        if (l.StartDate.Year == l.EndDate.Year)
        {
            var balance = await db.LeaveBalances.FirstOrDefaultAsync(x => x.EmployeeId == l.EmployeeId && x.LeaveType == l.LeaveType && x.Year == l.StartDate.Year, ct);
            if (balance is not null)
            {
                var consume = balance.Consume(days);
                if (consume.IsFailure) return consume;
            }
        }
        var res = l.Approve();
        if (res.IsFailure) return res;
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record RejectLeaveCommand(Guid LeaveId) : ICommand;
public sealed class RejectLeaveHandler(IHrDbContext db) : IRequestHandler<RejectLeaveCommand, Result>
{
    public async Task<Result> Handle(RejectLeaveCommand request, CancellationToken ct)
    {
        var leave = await db.LeaveRequests.FirstOrDefaultAsync(x => x.Id == request.LeaveId, ct);
        if (leave is null) return Error.NotFound("hr.leave.not_found", "Leave request not found.");
        var result = leave.Reject(); if (result.IsFailure) return result;
        await db.SaveChangesAsync(ct); return Result.Success();
    }
}

public sealed record GetLeavesQuery : IQuery<IReadOnlyList<LeaveRequestDto>>;
public sealed class GetLeavesHandler(IHrDbContext db) : IRequestHandler<GetLeavesQuery, Result<IReadOnlyList<LeaveRequestDto>>>
{
    public async Task<Result<IReadOnlyList<LeaveRequestDto>>> Handle(GetLeavesQuery request, CancellationToken ct)
    {
        var leaves = await db.LeaveRequests.AsNoTracking().OrderByDescending(l => l.StartDate).Take(100).ToListAsync(ct);
        var emps = await db.Employees.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.FullName, ct);
        return leaves.Select(l => new LeaveRequestDto(l.Id, l.EmployeeId, emps.GetValueOrDefault(l.EmployeeId, string.Empty), l.LeaveType, l.StartDate, l.EndDate, l.Status)).ToList();
    }
}

public sealed record RunPayrollCommand(DateOnly PeriodStart, DateOnly PeriodEnd, decimal TaxRate = 0.15m) : ICommand<PayrollRunDto>;
public sealed class RunPayrollHandler(IHrDbContext db, ITenantContext tenantContext)
    : IRequestHandler<RunPayrollCommand, Result<PayrollRunDto>>
{
    public async Task<Result<PayrollRunDto>> Handle(RunPayrollCommand request, CancellationToken ct)
    {
        var employees = await db.Employees.Where(e => e.Status == EmployeeStatus.Active).ToListAsync(ct);
        if (employees.Count == 0)
            return Error.Validation("hr.payroll.no_employees", "Onboard at least one active employee before running payroll.");

        var count = await db.PayrollRuns.CountAsync(ct);
        var runNumber = $"PR-{request.PeriodStart:yyyyMM}-{count + 1:D3}";
        var run = PayrollRun.Execute(tenantContext.TenantId, runNumber, request.PeriodStart, request.PeriodEnd, employees, request.TaxRate);

        db.PayrollRuns.Add(run);
        db.StageIntegrationEvent(new PayrollRunFinalized(tenantContext.TenantId, run.Id, run.PeriodStart, run.PeriodEnd, run.TotalGross, run.TotalNet));
        await db.SaveChangesAsync(ct);

        return new PayrollRunDto(run.Id, run.RunNumber, run.PeriodStart, run.PeriodEnd, run.Status, run.TotalGross, run.TotalNet,
            run.Payslips.Select(p => new PayslipDto(p.Id, p.EmployeeId, p.EmployeeName, p.GrossPay, p.Deductions, p.NetPay)).ToList());
    }
}

public sealed record GetPayrollRunsQuery : IQuery<IReadOnlyList<PayrollRunDto>>;
public sealed class GetPayrollRunsHandler(IHrDbContext db) : IRequestHandler<GetPayrollRunsQuery, Result<IReadOnlyList<PayrollRunDto>>>
{
    public async Task<Result<IReadOnlyList<PayrollRunDto>>> Handle(GetPayrollRunsQuery request, CancellationToken ct)
    {
        var runs = await db.PayrollRuns.AsNoTracking().Include(r => r.Payslips).OrderByDescending(r => r.PeriodStart).Take(50).ToListAsync(ct);
        return runs.Select(r => new PayrollRunDto(r.Id, r.RunNumber, r.PeriodStart, r.PeriodEnd, r.Status, r.TotalGross, r.TotalNet,
            r.Payslips.Select(p => new PayslipDto(p.Id, p.EmployeeId, p.EmployeeName, p.GrossPay, p.Deductions, p.NetPay)).ToList())).ToList();
    }
}
