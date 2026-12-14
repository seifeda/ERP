using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.HR.Domain.People;

public enum AttendanceSource { Manual = 1, Device = 2, Mobile = 3 }
public enum OvertimeStatus { Pending = 0, Approved = 1, Rejected = 2 }
public enum ShiftSwapStatus { Pending = 0, Approved = 1, Rejected = 2 }
public enum WorkArrangementType { Remote = 1, Hybrid = 2, Compressed = 3, FlexibleHours = 4 }

public sealed class AttendancePolicy : AggregateRoot, IAuditable
{
    private AttendancePolicy() { }
    public string TimeZoneId { get; private set; } = "Africa/Nairobi";
    public int ClockInOpensMinutesBeforeShift { get; private set; }
    public int ClockInClosesMinutesAfterShiftStart { get; private set; }
    public int ClockOutOpensMinutesBeforeShiftEnd { get; private set; }
    public int ClockOutClosesMinutesAfterShiftEnd { get; private set; }
    public static Result<AttendancePolicy> Configure(Guid tenantId, string timeZoneId, int clockInBefore, int clockInAfter, int clockOutBefore, int clockOutAfter)
    {
        var validation = ValidateSettings(timeZoneId, clockInBefore, clockInAfter, clockOutBefore, clockOutAfter);
        if (validation.IsFailure) return validation.Error;
        var item = new AttendancePolicy { TimeZoneId = timeZoneId.Trim(), ClockInOpensMinutesBeforeShift = clockInBefore,
            ClockInClosesMinutesAfterShiftStart = clockInAfter, ClockOutOpensMinutesBeforeShiftEnd = clockOutBefore,
            ClockOutClosesMinutesAfterShiftEnd = clockOutAfter };
        item.AssignTenant(tenantId); return item;
    }
    public Result ChangeSettings(string timeZoneId, int clockInBefore, int clockInAfter, int clockOutBefore, int clockOutAfter)
    {
        var validation = ValidateSettings(timeZoneId, clockInBefore, clockInAfter, clockOutBefore, clockOutAfter);
        if (validation.IsFailure) return validation;
        TimeZoneId = timeZoneId.Trim(); ClockInOpensMinutesBeforeShift = clockInBefore; ClockInClosesMinutesAfterShiftStart = clockInAfter;
        ClockOutOpensMinutesBeforeShiftEnd = clockOutBefore; ClockOutClosesMinutesAfterShiftEnd = clockOutAfter;
        return Result.Success();
    }
    private static Result ValidateSettings(string timeZoneId, int clockInBefore, int clockInAfter, int clockOutBefore, int clockOutAfter)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId) || timeZoneId.Length > 80 || clockInBefore is < 0 or > 720 ||
            clockInAfter is < 0 or > 720 || clockOutBefore is < 0 or > 720 || clockOutAfter is < 0 or > 720)
            return Error.Validation("hr.attendance_policy.invalid", "Choose a time zone and clock windows between zero and 720 minutes.");
        try { _ = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId); }
        catch (TimeZoneNotFoundException) { return Error.Validation("hr.attendance_policy.time_zone", "The selected company time zone is not installed on this server."); }
        catch (InvalidTimeZoneException) { return Error.Validation("hr.attendance_policy.time_zone", "The selected company time zone is invalid."); }
        return Result.Success();
    }
}

public sealed class LeaveBalance : AggregateRoot, IAuditable
{
    private LeaveBalance() { }
    public Guid EmployeeId { get; private set; }
    public string LeaveType { get; private set; } = "Annual";
    public int Year { get; private set; }
    public decimal EntitledDays { get; private set; }
    public decimal UsedDays { get; private set; }
    public decimal CarriedDays { get; private set; }
    public decimal AvailableDays => EntitledDays + CarriedDays - UsedDays;

    public static Result<LeaveBalance> Configure(Guid tenantId, Guid employeeId, string leaveType, int year, decimal entitledDays, decimal carriedDays = 0)
    {
        if (employeeId == Guid.Empty || string.IsNullOrWhiteSpace(leaveType) || year < 2000 || entitledDays < 0 || carriedDays < 0)
            return Error.Validation("hr.leave_balance.invalid", "Employee, leave type, year, and non-negative entitlement values are required.");
        var balance = new LeaveBalance { EmployeeId = employeeId, LeaveType = leaveType.Trim(), Year = year, EntitledDays = entitledDays, CarriedDays = carriedDays };
        balance.AssignTenant(tenantId);
        return balance;
    }

    public Result Consume(decimal days)
    {
        if (days <= 0) return Error.Validation("hr.leave_balance.days_invalid", "Leave days must be positive.");
        if (days > AvailableDays) return Error.Validation("hr.leave_balance.insufficient", "The employee does not have enough available leave days.");
        UsedDays += days;
        return Result.Success();
    }
}

public sealed class AttendanceRecord : AggregateRoot, IAuditable
{
    private AttendanceRecord() { }
    public Guid EmployeeId { get; private set; }
    public DateOnly WorkDate { get; private set; }
    public DateTimeOffset ClockInAt { get; private set; }
    public DateTimeOffset? ClockOutAt { get; private set; }
    public decimal? ClockInLatitude { get; private set; }
    public decimal? ClockInLongitude { get; private set; }
    public decimal? ClockOutLatitude { get; private set; }
    public decimal? ClockOutLongitude { get; private set; }
    public AttendanceSource Source { get; private set; }
    public string? ExternalEventId { get; private set; }
    public string Status { get; private set; } = "Present";
    public decimal WorkedHours => ClockOutAt is null ? 0 : Math.Max(0, (decimal)(ClockOutAt.Value - ClockInAt).TotalHours);

    public static Result<AttendanceRecord> ClockIn(Guid tenantId, Guid employeeId, DateTimeOffset at, AttendanceSource source, decimal? latitude, decimal? longitude, string? externalEventId)
    {
        if (employeeId == Guid.Empty || !CoordinatesValid(latitude, longitude)) return Error.Validation("hr.attendance.invalid", "A valid employee and GPS coordinates are required.");
        var item = new AttendanceRecord { EmployeeId = employeeId, WorkDate = DateOnly.FromDateTime(at.Date), ClockInAt = at,
            ClockInLatitude = latitude, ClockInLongitude = longitude, Source = source, ExternalEventId = Clean(externalEventId) };
        item.AssignTenant(tenantId);
        return item;
    }

    public Result ClockOut(DateTimeOffset at, decimal? latitude, decimal? longitude, string? externalEventId)
    {
        if (ClockOutAt is not null) return Error.Conflict("hr.attendance.already_clocked_out", "This attendance record already has a clock-out.");
        if (at < ClockInAt || !CoordinatesValid(latitude, longitude)) return Error.Validation("hr.attendance.clock_out_invalid", "Clock-out must be after clock-in and coordinates must be valid.");
        ClockOutAt = at; ClockOutLatitude = latitude; ClockOutLongitude = longitude; ExternalEventId = Clean(externalEventId) ?? ExternalEventId;
        return Result.Success();
    }
    private static bool CoordinatesValid(decimal? lat, decimal? lon) => (lat is null && lon is null) || (lat is >= -90 and <= 90 && lon is >= -180 and <= 180);
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed class ShiftPattern : AggregateRoot, IAuditable
{
    private ShiftPattern() { }
    public string Name { get; private set; } = string.Empty;
    public TimeOnly StartTime { get; private set; }
    public TimeOnly EndTime { get; private set; }
    public int WeekdayMask { get; private set; }
    public decimal BreakMinutes { get; private set; }
    public bool IsActive { get; private set; }
    public static Result<ShiftPattern> Create(Guid tenantId, string name, TimeOnly start, TimeOnly end, int weekdayMask, decimal breakMinutes)
    {
        if (string.IsNullOrWhiteSpace(name) || start == end || weekdayMask is < 1 or > 127 || breakMinutes < 0)
            return Error.Validation("hr.shift.invalid", "Shift name, distinct start/end times, valid weekday mask, and non-negative break are required.");
        var item = new ShiftPattern { Name = name.Trim(), StartTime = start, EndTime = end, WeekdayMask = weekdayMask, BreakMinutes = breakMinutes, IsActive = true };
        item.AssignTenant(tenantId); return item;
    }
}

public sealed class ShiftAssignment : AggregateRoot, IAuditable
{
    private ShiftAssignment() { }
    public Guid EmployeeId { get; private set; }
    public Guid ShiftPatternId { get; private set; }
    public DateOnly EffectiveFrom { get; private set; }
    public DateOnly? EffectiveTo { get; private set; }
    public static Result<ShiftAssignment> Assign(Guid tenantId, Guid employeeId, Guid patternId, DateOnly from, DateOnly? to)
    {
        if (employeeId == Guid.Empty || patternId == Guid.Empty || (to is not null && to < from)) return Error.Validation("hr.shift_assignment.invalid", "Employee, shift, and valid effective dates are required.");
        var item = new ShiftAssignment { EmployeeId = employeeId, ShiftPatternId = patternId, EffectiveFrom = from, EffectiveTo = to };
        item.AssignTenant(tenantId); return item;
    }
}

public sealed class ShiftSwapRequest : AggregateRoot, IAuditable
{
    private ShiftSwapRequest() { }
    public Guid RequestingEmployeeId { get; private set; }
    public Guid PartnerEmployeeId { get; private set; }
    public DateOnly WorkDate { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public ShiftSwapStatus Status { get; private set; }
    public static Result<ShiftSwapRequest> Request(Guid tenantId, Guid requesterId, Guid partnerId, DateOnly date, string reason)
    {
        if (requesterId == Guid.Empty || partnerId == Guid.Empty || requesterId == partnerId || string.IsNullOrWhiteSpace(reason))
            return Error.Validation("hr.shift_swap.invalid", "Two different employees and a reason are required for a shift swap.");
        var item = new ShiftSwapRequest { RequestingEmployeeId = requesterId, PartnerEmployeeId = partnerId, WorkDate = date, Reason = reason.Trim(), Status = ShiftSwapStatus.Pending };
        item.AssignTenant(tenantId); return item;
    }
    public Result Decide(bool approve)
    {
        if (Status != ShiftSwapStatus.Pending) return Error.Conflict("hr.shift_swap.decided", "Shift swap has already been decided.");
        Status = approve ? ShiftSwapStatus.Approved : ShiftSwapStatus.Rejected; return Result.Success();
    }
}

public sealed class OvertimeRequest : AggregateRoot, IAuditable
{
    private OvertimeRequest() { }
    public Guid EmployeeId { get; private set; }
    public DateOnly WorkDate { get; private set; }
    public decimal Hours { get; private set; }
    public decimal RateMultiplier { get; private set; }
    public OvertimeStatus Status { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public static Result<OvertimeRequest> Submit(Guid tenantId, Guid employeeId, DateOnly date, decimal hours, decimal multiplier, string reason)
    {
        if (employeeId == Guid.Empty || hours <= 0 || hours > 24 || multiplier < 1 || multiplier > 5 || string.IsNullOrWhiteSpace(reason))
            return Error.Validation("hr.overtime.invalid", "Employee, hours (up to 24), multiplier (1–5), and reason are required.");
        var item = new OvertimeRequest { EmployeeId = employeeId, WorkDate = date, Hours = hours, RateMultiplier = multiplier, Reason = reason.Trim(), Status = OvertimeStatus.Pending };
        item.AssignTenant(tenantId); return item;
    }
    public Result Decide(bool approve)
    {
        if (Status != OvertimeStatus.Pending) return Error.Conflict("hr.overtime.decided", "Overtime request has already been decided.");
        Status = approve ? OvertimeStatus.Approved : OvertimeStatus.Rejected; return Result.Success();
    }
}

public sealed class FlexibleWorkArrangement : AggregateRoot, IAuditable
{
    private FlexibleWorkArrangement() { }
    public Guid EmployeeId { get; private set; }
    public WorkArrangementType Type { get; private set; }
    public DateOnly StartDate { get; private set; }
    public DateOnly? EndDate { get; private set; }
    public string Notes { get; private set; } = string.Empty;
    public bool IsApproved { get; private set; }
    public bool IsRejected { get; private set; }
    public static Result<FlexibleWorkArrangement> Request(Guid tenantId, Guid employeeId, WorkArrangementType type, DateOnly start, DateOnly? end, string notes)
    {
        if (employeeId == Guid.Empty || (end is not null && end < start)) return Error.Validation("hr.flex_work.invalid", "Employee and valid effective dates are required.");
        var item = new FlexibleWorkArrangement { EmployeeId = employeeId, Type = type, StartDate = start, EndDate = end, Notes = notes?.Trim() ?? string.Empty };
        item.AssignTenant(tenantId); return item;
    }
    public void Approve() => IsApproved = true;
    public Result Decide(bool approve)
    {
        if (IsApproved || IsRejected) return Error.Conflict("hr.flex_work.decided", "Flexible work arrangement has already been decided.");
        IsApproved = approve; IsRejected = !approve; return Result.Success();
    }
}
