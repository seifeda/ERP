using ERP.Modules.HR.Application.Abstractions;
using ERP.Modules.HR.Domain.People;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.HR.Application.People;

public sealed record AttendanceDto(Guid Id, Guid EmployeeId, DateOnly WorkDate, DateTimeOffset ClockInAt, DateTimeOffset? ClockOutAt,
    decimal? ClockInLatitude, decimal? ClockInLongitude, AttendanceSource Source, string Status);
public sealed record LeaveBalanceDto(Guid EmployeeId, string LeaveType, int Year, decimal EntitledDays, decimal CarriedDays, decimal UsedDays, decimal AvailableDays);
public sealed record AbsenceTrendDto(DateOnly From, DateOnly To, int LeaveDays, int AttendanceDays, int MissingClockOuts, int RemoteCheckIns);
public sealed record ClockInCommand(Guid EmployeeId, DateTimeOffset At, AttendanceSource Source = AttendanceSource.Manual,
    decimal? Latitude = null, decimal? Longitude = null, string? ExternalEventId = null) : ICommand<AttendanceDto>;
public sealed class ClockInHandler(IHrDbContext db, ITenantContext tenant) : IRequestHandler<ClockInCommand, Result<AttendanceDto>>
{
    public async Task<Result<AttendanceDto>> Handle(ClockInCommand r, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(r.ExternalEventId))
        {
            var prior = await db.AttendanceRecords.AsNoTracking().FirstOrDefaultAsync(x => x.ExternalEventId == r.ExternalEventId, ct);
            if (prior is not null) return ToDto(prior);
        }
        if (!await db.Employees.AnyAsync(e => e.Id == r.EmployeeId, ct)) return Error.NotFound("hr.employee.not_found", "Employee not found.");
        var date = DateOnly.FromDateTime(r.At.Date);
        if (await db.AttendanceRecords.AnyAsync(x => x.EmployeeId == r.EmployeeId && x.WorkDate == date, ct))
            return Error.Conflict("hr.attendance.duplicate", "An attendance record already exists for this employee and work date.");
        var result = AttendanceRecord.ClockIn(tenant.TenantId, r.EmployeeId, r.At, r.Source, r.Latitude, r.Longitude, r.ExternalEventId);
        if (result.IsFailure) return result.Error;
        db.AttendanceRecords.Add(result.Value); await db.SaveChangesAsync(ct); return ToDto(result.Value);
    }
    internal static AttendanceDto ToDto(AttendanceRecord x) => new(x.Id, x.EmployeeId, x.WorkDate, x.ClockInAt, x.ClockOutAt, x.ClockInLatitude, x.ClockInLongitude, x.Source, x.Status);
}

public sealed record ClockOutCommand(Guid EmployeeId, DateTimeOffset At, decimal? Latitude = null, decimal? Longitude = null, string? ExternalEventId = null) : ICommand<AttendanceDto>;
public sealed class ClockOutHandler(IHrDbContext db) : IRequestHandler<ClockOutCommand, Result<AttendanceDto>>
{
    public async Task<Result<AttendanceDto>> Handle(ClockOutCommand r, CancellationToken ct)
    {
        var date = DateOnly.FromDateTime(r.At.Date);
        var item = await db.AttendanceRecords.FirstOrDefaultAsync(x => x.EmployeeId == r.EmployeeId && x.WorkDate == date, ct);
        if (item is null) return Error.NotFound("hr.attendance.not_found", "No attendance record exists for this employee and date.");
        var result = item.ClockOut(r.At, r.Latitude, r.Longitude, r.ExternalEventId); if (result.IsFailure) return result.Error;
        await db.SaveChangesAsync(ct); return ClockInHandler.ToDto(item);
    }
}

public sealed record GetAttendanceQuery(DateOnly From, DateOnly To, Guid? EmployeeId = null) : IQuery<IReadOnlyList<AttendanceDto>>;
public sealed class GetAttendanceHandler(IHrDbContext db) : IRequestHandler<GetAttendanceQuery, Result<IReadOnlyList<AttendanceDto>>>
{
    public async Task<Result<IReadOnlyList<AttendanceDto>>> Handle(GetAttendanceQuery r, CancellationToken ct)
    {
        if (r.To < r.From || r.To.DayNumber - r.From.DayNumber > 366) return Error.Validation("hr.attendance.range", "Choose a valid date range of at most one year.");
        var query = db.AttendanceRecords.AsNoTracking().Where(x => x.WorkDate >= r.From && x.WorkDate <= r.To);
        if (r.EmployeeId.HasValue) query = query.Where(x => x.EmployeeId == r.EmployeeId.Value);
        var data = await query.OrderBy(x => x.WorkDate).ThenBy(x => x.EmployeeId).ToListAsync(ct);
        return data.Select(ClockInHandler.ToDto).ToList();
    }
}

public sealed record ConfigureLeaveBalanceCommand(Guid EmployeeId, string LeaveType, int Year, decimal EntitledDays, decimal CarriedDays = 0) : ICommand<LeaveBalanceDto>;
public sealed class ConfigureLeaveBalanceHandler(IHrDbContext db, ITenantContext tenant) : IRequestHandler<ConfigureLeaveBalanceCommand, Result<LeaveBalanceDto>>
{
    public async Task<Result<LeaveBalanceDto>> Handle(ConfigureLeaveBalanceCommand r, CancellationToken ct)
    {
        if (!await db.Employees.AnyAsync(e => e.Id == r.EmployeeId, ct)) return Error.NotFound("hr.employee.not_found", "Employee not found.");
        var current = await db.LeaveBalances.FirstOrDefaultAsync(x => x.EmployeeId == r.EmployeeId && x.LeaveType == r.LeaveType && x.Year == r.Year, ct);
        if (current is not null) return Error.Conflict("hr.leave_balance.exists", "A balance for this employee, leave type, and year already exists.");
        var result = LeaveBalance.Configure(tenant.TenantId, r.EmployeeId, r.LeaveType, r.Year, r.EntitledDays, r.CarriedDays);
        if (result.IsFailure) return result.Error;
        var balance = result.Value; db.LeaveBalances.Add(balance); await db.SaveChangesAsync(ct);
        return new LeaveBalanceDto(balance.EmployeeId, balance.LeaveType, balance.Year, balance.EntitledDays, balance.CarriedDays, balance.UsedDays, balance.AvailableDays);
    }
}
public sealed record GetLeaveBalancesQuery(Guid? EmployeeId = null, int? Year = null) : IQuery<IReadOnlyList<LeaveBalanceDto>>;
public sealed class GetLeaveBalancesHandler(IHrDbContext db) : IRequestHandler<GetLeaveBalancesQuery, Result<IReadOnlyList<LeaveBalanceDto>>>
{
    public async Task<Result<IReadOnlyList<LeaveBalanceDto>>> Handle(GetLeaveBalancesQuery r, CancellationToken ct)
    {
        var q = db.LeaveBalances.AsNoTracking().AsQueryable(); if (r.EmployeeId.HasValue) q = q.Where(x => x.EmployeeId == r.EmployeeId);
        if (r.Year.HasValue) q = q.Where(x => x.Year == r.Year); var list = await q.OrderBy(x => x.Year).ThenBy(x => x.LeaveType).ToListAsync(ct);
        return list.Select(x => new LeaveBalanceDto(x.EmployeeId, x.LeaveType, x.Year, x.EntitledDays, x.CarriedDays, x.UsedDays, x.AvailableDays)).ToList();
    }
}

public sealed record CreateShiftPatternCommand(string Name, TimeOnly StartTime, TimeOnly EndTime, int WeekdayMask, decimal BreakMinutes) : ICommand<Guid>;
public sealed class CreateShiftPatternHandler(IHrDbContext db, ITenantContext tenant) : IRequestHandler<CreateShiftPatternCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(CreateShiftPatternCommand r, CancellationToken ct)
    {
        var result = ShiftPattern.Create(tenant.TenantId, r.Name, r.StartTime, r.EndTime, r.WeekdayMask, r.BreakMinutes); if (result.IsFailure) return result.Error;
        db.ShiftPatterns.Add(result.Value); await db.SaveChangesAsync(ct); return result.Value.Id;
    }
}
public sealed record AssignShiftCommand(Guid EmployeeId, Guid ShiftPatternId, DateOnly EffectiveFrom, DateOnly? EffectiveTo) : ICommand<Guid>;
public sealed class AssignShiftHandler(IHrDbContext db, ITenantContext tenant) : IRequestHandler<AssignShiftCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(AssignShiftCommand r, CancellationToken ct)
    {
        if (!await db.Employees.AnyAsync(x => x.Id == r.EmployeeId, ct) || !await db.ShiftPatterns.AnyAsync(x => x.Id == r.ShiftPatternId && x.IsActive, ct))
            return Error.NotFound("hr.shift.reference_not_found", "Employee or active shift pattern was not found.");
        var result = ShiftAssignment.Assign(tenant.TenantId, r.EmployeeId, r.ShiftPatternId, r.EffectiveFrom, r.EffectiveTo); if (result.IsFailure) return result.Error;
        db.ShiftAssignments.Add(result.Value); await db.SaveChangesAsync(ct); return result.Value.Id;
    }
}

public sealed record RequestShiftSwapCommand(Guid RequestingEmployeeId, Guid PartnerEmployeeId, DateOnly WorkDate, string Reason) : ICommand<Guid>;
public sealed class RequestShiftSwapHandler(IHrDbContext db, ITenantContext tenant) : IRequestHandler<RequestShiftSwapCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(RequestShiftSwapCommand r, CancellationToken ct)
    {
        if (!await db.Employees.AnyAsync(x => x.Id == r.RequestingEmployeeId, ct) || !await db.Employees.AnyAsync(x => x.Id == r.PartnerEmployeeId, ct))
            return Error.NotFound("hr.employee.not_found", "Both employees must exist in this tenant.");
        var result = ShiftSwapRequest.Request(tenant.TenantId, r.RequestingEmployeeId, r.PartnerEmployeeId, r.WorkDate, r.Reason); if (result.IsFailure) return result.Error;
        db.ShiftSwapRequests.Add(result.Value); await db.SaveChangesAsync(ct); return result.Value.Id;
    }
}
public sealed record DecideShiftSwapCommand(Guid RequestId, bool Approve) : ICommand;
public sealed class DecideShiftSwapHandler(IHrDbContext db) : IRequestHandler<DecideShiftSwapCommand, Result>
{
    public async Task<Result> Handle(DecideShiftSwapCommand r, CancellationToken ct)
    {
        var item = await db.ShiftSwapRequests.FirstOrDefaultAsync(x => x.Id == r.RequestId, ct); if (item is null) return Error.NotFound("hr.shift_swap.not_found", "Shift swap was not found.");
        var result = item.Decide(r.Approve); if (result.IsFailure) return result; await db.SaveChangesAsync(ct); return Result.Success();
    }
}

public sealed record SubmitOvertimeCommand(Guid EmployeeId, DateOnly WorkDate, decimal Hours, decimal RateMultiplier, string Reason) : ICommand<Guid>;
public sealed class SubmitOvertimeHandler(IHrDbContext db, ITenantContext tenant) : IRequestHandler<SubmitOvertimeCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(SubmitOvertimeCommand r, CancellationToken ct)
    {
        if (!await db.Employees.AnyAsync(x => x.Id == r.EmployeeId, ct)) return Error.NotFound("hr.employee.not_found", "Employee not found.");
        var result = OvertimeRequest.Submit(tenant.TenantId, r.EmployeeId, r.WorkDate, r.Hours, r.RateMultiplier, r.Reason); if (result.IsFailure) return result.Error;
        db.OvertimeRequests.Add(result.Value); await db.SaveChangesAsync(ct); return result.Value.Id;
    }
}
public sealed record DecideOvertimeCommand(Guid RequestId, bool Approve) : ICommand;
public sealed class DecideOvertimeHandler(IHrDbContext db) : IRequestHandler<DecideOvertimeCommand, Result>
{
    public async Task<Result> Handle(DecideOvertimeCommand r, CancellationToken ct)
    {
        var item = await db.OvertimeRequests.FirstOrDefaultAsync(x => x.Id == r.RequestId, ct); if (item is null) return Error.NotFound("hr.overtime.not_found", "Overtime request not found.");
        var result = item.Decide(r.Approve); if (result.IsFailure) return result; await db.SaveChangesAsync(ct); return Result.Success();
    }
}

public sealed record RequestFlexibleWorkCommand(Guid EmployeeId, WorkArrangementType Type, DateOnly StartDate, DateOnly? EndDate, string Notes) : ICommand<Guid>;
public sealed class RequestFlexibleWorkHandler(IHrDbContext db, ITenantContext tenant) : IRequestHandler<RequestFlexibleWorkCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(RequestFlexibleWorkCommand r, CancellationToken ct)
    {
        if (!await db.Employees.AnyAsync(x => x.Id == r.EmployeeId, ct)) return Error.NotFound("hr.employee.not_found", "Employee not found.");
        var result = FlexibleWorkArrangement.Request(tenant.TenantId, r.EmployeeId, r.Type, r.StartDate, r.EndDate, r.Notes); if (result.IsFailure) return result.Error;
        db.FlexibleWorkArrangements.Add(result.Value); await db.SaveChangesAsync(ct); return result.Value.Id;
    }
}
public sealed record DecideFlexibleWorkCommand(Guid ArrangementId, bool Approve) : ICommand;
public sealed class DecideFlexibleWorkHandler(IHrDbContext db) : IRequestHandler<DecideFlexibleWorkCommand, Result>
{
    public async Task<Result> Handle(DecideFlexibleWorkCommand r, CancellationToken ct)
    {
        var item = await db.FlexibleWorkArrangements.FirstOrDefaultAsync(x => x.Id == r.ArrangementId, ct); if (item is null) return Error.NotFound("hr.flex_work.not_found", "Flexible work arrangement was not found.");
        var result = item.Decide(r.Approve); if (result.IsFailure) return result; await db.SaveChangesAsync(ct); return Result.Success();
    }
}
public sealed record GetAbsenceTrendQuery(DateOnly From, DateOnly To) : IQuery<AbsenceTrendDto>;
public sealed class GetAbsenceTrendHandler(IHrDbContext db) : IRequestHandler<GetAbsenceTrendQuery, Result<AbsenceTrendDto>>
{
    public async Task<Result<AbsenceTrendDto>> Handle(GetAbsenceTrendQuery r, CancellationToken ct)
    {
        if (r.To < r.From || r.To.DayNumber - r.From.DayNumber > 366) return Error.Validation("hr.absence.range", "Choose a valid date range of at most one year.");
        var leave = await db.LeaveRequests.AsNoTracking().Where(x => x.Status == LeaveStatus.Approved && x.StartDate <= r.To && x.EndDate >= r.From).ToListAsync(ct);
        var attendance = await db.AttendanceRecords.AsNoTracking().Where(x => x.WorkDate >= r.From && x.WorkDate <= r.To).ToListAsync(ct);
        var days = leave.Sum(x => Math.Max(0, Math.Min(x.EndDate.DayNumber, r.To.DayNumber) - Math.Max(x.StartDate.DayNumber, r.From.DayNumber) + 1));
        return new AbsenceTrendDto(r.From, r.To, days, attendance.Count, attendance.Count(x => x.ClockOutAt is null), attendance.Count(x => x.Source == AttendanceSource.Mobile));
    }
}
