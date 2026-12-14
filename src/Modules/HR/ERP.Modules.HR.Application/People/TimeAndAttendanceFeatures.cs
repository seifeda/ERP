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
        var item = await db.AttendanceRecords.Where(x => x.EmployeeId == r.EmployeeId && x.ClockOutAt == null)
            .OrderByDescending(x => x.WorkDate).FirstOrDefaultAsync(ct);
        if (item is null) return Error.NotFound("hr.attendance.not_found", "No attendance record exists for this employee and date.");
        var result = item.ClockOut(r.At, r.Latitude, r.Longitude, r.ExternalEventId); if (result.IsFailure) return result.Error;
        await db.SaveChangesAsync(ct); return ClockInHandler.ToDto(item);
    }
}

public sealed record AttendancePolicyDto(Guid Id, string TimeZoneId, int ClockInOpensMinutesBeforeShift,
    int ClockInClosesMinutesAfterShiftStart, int ClockOutOpensMinutesBeforeShiftEnd, int ClockOutClosesMinutesAfterShiftEnd);
public sealed record ConfigureAttendancePolicyCommand(string TimeZoneId, int ClockInOpensMinutesBeforeShift,
    int ClockInClosesMinutesAfterShiftStart, int ClockOutOpensMinutesBeforeShiftEnd, int ClockOutClosesMinutesAfterShiftEnd) : ICommand<AttendancePolicyDto>;
public sealed class ConfigureAttendancePolicyHandler(IHrDbContext db, ITenantContext tenant) : IRequestHandler<ConfigureAttendancePolicyCommand, Result<AttendancePolicyDto>>
{
    public async Task<Result<AttendancePolicyDto>> Handle(ConfigureAttendancePolicyCommand r, CancellationToken ct)
    {
        var policy = await db.AttendancePolicies.FirstOrDefaultAsync(ct);
        if (policy is null)
        {
            var created = AttendancePolicy.Configure(tenant.TenantId, r.TimeZoneId, r.ClockInOpensMinutesBeforeShift,
                r.ClockInClosesMinutesAfterShiftStart, r.ClockOutOpensMinutesBeforeShiftEnd, r.ClockOutClosesMinutesAfterShiftEnd);
            if (created.IsFailure) return created.Error;
            policy = created.Value; db.AttendancePolicies.Add(policy);
        }
        else
        {
            var update = policy.ChangeSettings(r.TimeZoneId, r.ClockInOpensMinutesBeforeShift,
                r.ClockInClosesMinutesAfterShiftStart, r.ClockOutOpensMinutesBeforeShiftEnd, r.ClockOutClosesMinutesAfterShiftEnd);
            if (update.IsFailure) return update.Error;
        }
        await db.SaveChangesAsync(ct); return Map(policy);
    }
    internal static AttendancePolicyDto Map(AttendancePolicy p) => new(p.Id, p.TimeZoneId, p.ClockInOpensMinutesBeforeShift,
        p.ClockInClosesMinutesAfterShiftStart, p.ClockOutOpensMinutesBeforeShiftEnd, p.ClockOutClosesMinutesAfterShiftEnd);
}
public sealed record GetAttendancePolicyQuery : IQuery<AttendancePolicyDto?>;
public sealed class GetAttendancePolicyHandler(IHrDbContext db) : IRequestHandler<GetAttendancePolicyQuery, Result<AttendancePolicyDto?>>
{
    public async Task<Result<AttendancePolicyDto?>> Handle(GetAttendancePolicyQuery r, CancellationToken ct)
    {
        var policy = await db.AttendancePolicies.AsNoTracking().FirstOrDefaultAsync(ct);
        return policy is null ? (AttendancePolicyDto?)null : ConfigureAttendancePolicyHandler.Map(policy);
    }
}
public sealed record ShiftPatternDto(Guid Id, string Name, TimeOnly StartTime, TimeOnly EndTime, int WeekdayMask, decimal BreakMinutes, bool IsActive);
public sealed record GetShiftPatternsQuery : IQuery<IReadOnlyList<ShiftPatternDto>>;
public sealed class GetShiftPatternsHandler(IHrDbContext db) : IRequestHandler<GetShiftPatternsQuery, Result<IReadOnlyList<ShiftPatternDto>>>
{
    public async Task<Result<IReadOnlyList<ShiftPatternDto>>> Handle(GetShiftPatternsQuery r, CancellationToken ct) =>
        (await db.ShiftPatterns.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct))
        .Select(x => new ShiftPatternDto(x.Id, x.Name, x.StartTime, x.EndTime, x.WeekdayMask, x.BreakMinutes, x.IsActive)).ToList();
}
public sealed record ShiftAssignmentDto(Guid Id, Guid EmployeeId, string EmployeeName, Guid ShiftPatternId, string ShiftName,
    TimeOnly StartTime, TimeOnly EndTime, int WeekdayMask, DateOnly EffectiveFrom, DateOnly? EffectiveTo);
public sealed record GetShiftAssignmentsQuery(Guid? EmployeeId = null) : IQuery<IReadOnlyList<ShiftAssignmentDto>>;
public sealed class GetShiftAssignmentsHandler(IHrDbContext db) : IRequestHandler<GetShiftAssignmentsQuery, Result<IReadOnlyList<ShiftAssignmentDto>>>
{
    public async Task<Result<IReadOnlyList<ShiftAssignmentDto>>> Handle(GetShiftAssignmentsQuery r, CancellationToken ct)
    {
        var q = from a in db.ShiftAssignments.AsNoTracking()
            join e in db.Employees.AsNoTracking() on a.EmployeeId equals e.Id
            join p in db.ShiftPatterns.AsNoTracking() on a.ShiftPatternId equals p.Id
            select new ShiftAssignmentDto(a.Id, e.Id, e.FullName, p.Id, p.Name, p.StartTime, p.EndTime, p.WeekdayMask, a.EffectiveFrom, a.EffectiveTo);
        if (r.EmployeeId.HasValue) q = q.Where(x => x.EmployeeId == r.EmployeeId.Value);
        return (await q.OrderByDescending(x => x.EffectiveFrom).Take(500).ToListAsync(ct));
    }
}

public sealed record MyAttendanceStatusDto(bool IsEmployeeLinked, Guid? EmployeeId, string EmployeeName, string TimeZoneId,
    DateTimeOffset LocalNow, DateOnly? WorkDate, TimeOnly? ShiftStart, TimeOnly? ShiftEnd, DateTimeOffset? ClockInAt,
    DateTimeOffset? ClockOutAt, bool CanClockIn, bool CanClockOut, string Message);
public sealed record GetMyAttendanceStatusQuery(string IdentityUserId) : IQuery<MyAttendanceStatusDto>;
public sealed class GetMyAttendanceStatusHandler(IHrDbContext db, IDateTimeProvider clock)
    : IRequestHandler<GetMyAttendanceStatusQuery, Result<MyAttendanceStatusDto>>
{
    public async Task<Result<MyAttendanceStatusDto>> Handle(GetMyAttendanceStatusQuery r, CancellationToken ct) =>
        await MyAttendanceService.GetStatusAsync(db, r.IdentityUserId, clock.UtcNow, ct);
}

internal static class MyAttendanceService
{
    public static async Task<Result<MyAttendanceStatusDto>> GetStatusAsync(IHrDbContext db, string identityUserId, DateTimeOffset utcNow, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(identityUserId) || identityUserId == "system")
            return Error.NotFound("hr.attendance.employee_unlinked", "Sign in with an employee account to use self-service attendance.");
        var employee = await db.Employees.FirstOrDefaultAsync(x => x.IdentityUserId == identityUserId && x.Status == EmployeeStatus.Active, ct);
        if (employee is null) return Error.NotFound("hr.attendance.employee_unlinked", "Your account is not linked to an active employee record. Ask HR to link your account.");
        var policy = await db.AttendancePolicies.AsNoTracking().FirstOrDefaultAsync(ct);
        if (policy is null) return Error.Validation("hr.attendance.policy_missing", "HR has not configured company attendance time and clock windows yet.");
        var zone = TimeZoneInfo.FindSystemTimeZoneById(policy.TimeZoneId);
        var localNow = TimeZoneInfo.ConvertTime(utcNow, zone);
        var openRecord = await db.AttendanceRecords.AsNoTracking().Where(x => x.EmployeeId == employee.Id && x.ClockOutAt == null)
            .OrderByDescending(x => x.WorkDate).FirstOrDefaultAsync(ct);
        var workDate = openRecord?.WorkDate ?? DateOnly.FromDateTime(localNow.DateTime);
        var assignment = await db.ShiftAssignments.AsNoTracking().Where(x => x.EmployeeId == employee.Id && x.EffectiveFrom <= workDate &&
                (x.EffectiveTo == null || x.EffectiveTo >= workDate)).OrderByDescending(x => x.EffectiveFrom).FirstOrDefaultAsync(ct);
        if (assignment is null) return new MyAttendanceStatusDto(true, employee.Id, employee.FullName, zone.Id, localNow,
            openRecord?.WorkDate, null, null, openRecord?.ClockInAt, openRecord?.ClockOutAt, false, false,
            openRecord is null ? "HR has not assigned you a shift for today." : "Your open attendance has no matching shift assignment. Contact HR.");
        var shift = await db.ShiftPatterns.AsNoTracking().FirstOrDefaultAsync(x => x.Id == assignment.ShiftPatternId && x.IsActive, ct);
        if (shift is null) return Error.Conflict("hr.attendance.shift_missing", "Your assigned shift is inactive or unavailable. Contact HR.");
        var dayBit = 1 << (((int)workDate.DayOfWeek + 6) % 7); // Monday is bit zero.
        var shiftStartLocal = workDate.ToDateTime(shift.StartTime, DateTimeKind.Unspecified);
        var shiftEndDate = shift.EndTime <= shift.StartTime ? workDate.AddDays(1) : workDate;
        var shiftEndLocal = shiftEndDate.ToDateTime(shift.EndTime, DateTimeKind.Unspecified);
        if ((shift.WeekdayMask & dayBit) == 0 && openRecord is null)
            return new MyAttendanceStatusDto(true, employee.Id, employee.FullName, zone.Id, localNow, workDate,
                shift.StartTime, shift.EndTime, null, null, false, false, "Today is not a work day in your assigned shift pattern.");
        if (zone.IsInvalidTime(shiftStartLocal) || zone.IsInvalidTime(shiftEndLocal))
            return Error.Validation("hr.attendance.shift_dst_invalid", "The assigned shift falls in a daylight-saving time gap for the company time zone.");
        var shiftStart = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(shiftStartLocal, zone));
        var shiftEnd = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(shiftEndLocal, zone));
        var canClockIn = openRecord is null && !await db.AttendanceRecords.AnyAsync(x => x.EmployeeId == employee.Id && x.WorkDate == workDate, ct) &&
            utcNow >= shiftStart.AddMinutes(-policy.ClockInOpensMinutesBeforeShift) && utcNow <= shiftStart.AddMinutes(policy.ClockInClosesMinutesAfterShiftStart);
        var canClockOut = openRecord is not null && utcNow >= shiftEnd.AddMinutes(-policy.ClockOutOpensMinutesBeforeShiftEnd) &&
            utcNow <= shiftEnd.AddMinutes(policy.ClockOutClosesMinutesAfterShiftEnd);
        var clockOutOpensAt = TimeZoneInfo.ConvertTime(shiftEnd.AddMinutes(-policy.ClockOutOpensMinutesBeforeShiftEnd), zone);
        var clockOutClosesAt = TimeZoneInfo.ConvertTime(shiftEnd.AddMinutes(policy.ClockOutClosesMinutesAfterShiftEnd), zone);
        var clockInOpensAt = TimeZoneInfo.ConvertTime(shiftStart.AddMinutes(-policy.ClockInOpensMinutesBeforeShift), zone);
        var message = openRecord is not null
            ? canClockOut ? "Your shift is active. You can clock out now." : utcNow < shiftEnd.AddMinutes(-policy.ClockOutOpensMinutesBeforeShiftEnd)
                ? $"Clock out is available from {clockOutOpensAt:HH:mm} company time."
                : $"The clock-out window closed at {clockOutClosesAt:HH:mm} company time. Contact HR to correct your attendance."
            : canClockIn ? "Your assigned shift is open for clock-in." : utcNow < shiftStart.AddMinutes(-policy.ClockInOpensMinutesBeforeShift)
                ? $"Clock in opens at {clockInOpensAt:HH:mm} company time."
                : utcNow > shiftStart.AddMinutes(policy.ClockInClosesMinutesAfterShiftStart)
                    ? "The clock-in window for your assigned shift has closed." : "Your attendance is already recorded for this shift date.";
        return new MyAttendanceStatusDto(true, employee.Id, employee.FullName, zone.Id, localNow, workDate, shift.StartTime,
            shift.EndTime, openRecord?.ClockInAt, openRecord?.ClockOutAt, canClockIn, canClockOut, message);
    }
}

public sealed record ClockInForMeCommand(string IdentityUserId) : ICommand<AttendanceDto>;
public sealed class ClockInForMeHandler(IHrDbContext db, IDateTimeProvider clock, ITenantContext tenant)
    : IRequestHandler<ClockInForMeCommand, Result<AttendanceDto>>
{
    public async Task<Result<AttendanceDto>> Handle(ClockInForMeCommand r, CancellationToken ct)
    {
        var state = await MyAttendanceService.GetStatusAsync(db, r.IdentityUserId, clock.UtcNow, ct); if (state.IsFailure) return state.Error;
        if (!state.Value.CanClockIn || state.Value.EmployeeId is null) return Error.Conflict("hr.attendance.clock_in_window", state.Value.Message);
        var policy = await db.AttendancePolicies.FirstAsync(ct); var zone = TimeZoneInfo.FindSystemTimeZoneById(policy.TimeZoneId);
        var localNow = TimeZoneInfo.ConvertTime(clock.UtcNow, zone);
        var result = AttendanceRecord.ClockIn(tenant.TenantId, state.Value.EmployeeId.Value, localNow, AttendanceSource.Manual, null, null, null);
        if (result.IsFailure) return result.Error;
        db.AttendanceRecords.Add(result.Value); await db.SaveChangesAsync(ct); return ClockInHandler.ToDto(result.Value);
    }
}
public sealed record ClockOutForMeCommand(string IdentityUserId) : ICommand<AttendanceDto>;
public sealed class ClockOutForMeHandler(IHrDbContext db, IDateTimeProvider clock)
    : IRequestHandler<ClockOutForMeCommand, Result<AttendanceDto>>
{
    public async Task<Result<AttendanceDto>> Handle(ClockOutForMeCommand r, CancellationToken ct)
    {
        var state = await MyAttendanceService.GetStatusAsync(db, r.IdentityUserId, clock.UtcNow, ct); if (state.IsFailure) return state.Error;
        if (!state.Value.CanClockOut || state.Value.EmployeeId is null) return Error.Conflict("hr.attendance.clock_out_window", state.Value.Message);
        var policy = await db.AttendancePolicies.FirstAsync(ct); var zone = TimeZoneInfo.FindSystemTimeZoneById(policy.TimeZoneId);
        var localNow = TimeZoneInfo.ConvertTime(clock.UtcNow, zone);
        var item = await db.AttendanceRecords.FirstOrDefaultAsync(x => x.EmployeeId == state.Value.EmployeeId && x.ClockOutAt == null, ct);
        if (item is null) return Error.NotFound("hr.attendance.not_found", "There is no open attendance record to clock out.");
        var result = item.ClockOut(localNow, null, null, null); if (result.IsFailure) return result.Error;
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
        if (!await db.Employees.AnyAsync(x => x.Id == r.EmployeeId && x.Status == EmployeeStatus.Active, ct) || !await db.ShiftPatterns.AnyAsync(x => x.Id == r.ShiftPatternId && x.IsActive, ct))
            return Error.NotFound("hr.shift.reference_not_found", "Active employee or shift pattern was not found.");
        if (await db.ShiftAssignments.AnyAsync(x => x.EmployeeId == r.EmployeeId &&
            (x.EffectiveTo == null || x.EffectiveTo >= r.EffectiveFrom) && (r.EffectiveTo == null || x.EffectiveFrom <= r.EffectiveTo), ct))
            return Error.Conflict("hr.shift_assignment.overlap", "This employee already has a shift assignment that overlaps those effective dates.");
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
