using ERP.Modules.HR.Domain.People;
using Shouldly;
using Xunit;

namespace ERP.Modules.HR.Tests;

public sealed class TimeAndAttendanceDomainTests
{
    private static readonly Guid TenantId = Guid.CreateVersion7();

    [Fact]
    public void LeaveBalance_RejectsConsumptionAboveAvailableDays()
    {
        var balance = LeaveBalance.Configure(TenantId, Guid.CreateVersion7(), "Annual", 2026, 15, 2).Value;
        balance.Consume(10).IsSuccess.ShouldBeTrue();
        var result = balance.Consume(8);
        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("hr.leave_balance.insufficient");
        balance.AvailableDays.ShouldBe(7);
    }

    [Fact]
    public void Attendance_ValidatesGpsAndAllowsOneClockOut()
    {
        var now = DateTimeOffset.UtcNow;
        var invalid = AttendanceRecord.ClockIn(TenantId, Guid.CreateVersion7(), now, AttendanceSource.Mobile, 95, 10, null);
        invalid.IsFailure.ShouldBeTrue();

        var attendance = AttendanceRecord.ClockIn(TenantId, Guid.CreateVersion7(), now, AttendanceSource.Mobile, 9.03m, 38.74m, "evt-1").Value;
        attendance.ClockOut(now.AddHours(8), 9.03m, 38.74m, "evt-2").IsSuccess.ShouldBeTrue();
        attendance.WorkedHours.ShouldBe(8m);
        attendance.ClockOut(now.AddHours(9), null, null, null).Error.Code.ShouldBe("hr.attendance.already_clocked_out");
    }

    [Fact]
    public void Overtime_CannotBeDecidedTwice()
    {
        var request = OvertimeRequest.Submit(TenantId, Guid.CreateVersion7(), new DateOnly(2026, 4, 8), 2.5m, 1.5m, "Release support").Value;
        request.Decide(true).IsSuccess.ShouldBeTrue();
        request.Decide(false).Error.Code.ShouldBe("hr.overtime.decided");
    }

    [Fact]
    public void AttendancePolicy_ValidatesAndRetainsCompanyTimeWindows()
    {
        var policy = AttendancePolicy.Configure(TenantId, "Africa/Nairobi", 60, 120, 15, 240);
        policy.IsSuccess.ShouldBeTrue();
        policy.Value.TimeZoneId.ShouldBe("Africa/Nairobi");
        policy.Value.ClockInOpensMinutesBeforeShift.ShouldBe(60);

        var invalid = AttendancePolicy.Configure(TenantId, "Africa/Nairobi", 721, 120, 15, 240);
        invalid.IsFailure.ShouldBeTrue();
        invalid.Error.Code.ShouldBe("hr.attendance_policy.invalid");
    }

    [Fact]
    public void EmployeeCanBeLinkedToOnlyAnExplicitIdentityUserId()
    {
        var employee = Employee.Onboard(TenantId, "EMP-ATT-1", "Grace Hopper", "grace@example.test", 0, new DateOnly(2026, 1, 1)).Value;
        employee.LinkIdentityUser("identity-user-42").IsSuccess.ShouldBeTrue();
        employee.IdentityUserId.ShouldBe("identity-user-42");
        employee.LinkIdentityUser(" ").IsFailure.ShouldBeTrue();
    }
}
