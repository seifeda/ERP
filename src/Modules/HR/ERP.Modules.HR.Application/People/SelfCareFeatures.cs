using ERP.Modules.HR.Application.Abstractions;
using ERP.Modules.HR.Domain.People;
using ERP.Modules.Identity.Contracts;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using ERP.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.HR.Application.People;

public sealed record SelfCareProfileDto(
    Guid EmployeeId,
    string EmpCode,
    string FullName,
    string Email,
    string Phone,
    DateOnly? DateOfBirth,
    string Gender,
    string Address,
    string OrganizationName,
    string UnitName,
    string PositionTitle,
    EmploymentType EmploymentType,
    DateOnly HireDate,
    EmployeeStatus Status);

public sealed record ProfileUpdateRequestDto(
    Guid Id,
    Guid EmployeeId,
    string EmployeeName,
    string FieldName,
    string CurrentValue,
    string RequestedValue,
    string Reason,
    ProfileUpdateRequestStatus Status,
    string? ReviewedBy,
    DateTimeOffset? ReviewedAt,
    string? ReviewNotes);

public sealed record SelfCarePortalDto(
    SelfCareProfileDto Profile,
    MyAttendanceStatusDto? Attendance,
    IReadOnlyList<LeaveBalanceDto> LeaveBalances,
    IReadOnlyList<LeaveRequestDto> LeaveRequests,
    IReadOnlyList<BenefitEnrollmentDto> Benefits,
    IReadOnlyList<ProfileUpdateRequestDto> ProfileUpdateRequests);

public sealed record GetMySelfCarePortalQuery(string IdentityUserId) : IQuery<SelfCarePortalDto>;

public sealed class GetMySelfCarePortalHandler(
    IHrDbContext db,
    ISender sender) : IRequestHandler<GetMySelfCarePortalQuery, Result<SelfCarePortalDto>>
{
    public async Task<Result<SelfCarePortalDto>> Handle(GetMySelfCarePortalQuery request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.IdentityUserId))
            return Error.Validation("hr.selfcare.user_missing", "Authenticated user identity is required.");

        var normalized = request.IdentityUserId.Trim();
        var emp = await db.Employees.AsNoTracking()
            .FirstOrDefaultAsync(e => e.IdentityUserId == normalized, ct);

        if (emp is null)
            return Error.NotFound("hr.selfcare.employee_not_linked",
                $"No employee profile is linked to user '{normalized}'. Ask HR to link your employee record to your login ID.");

        var orgName = emp.OrganizationId.HasValue
            ? await db.Organizations.AsNoTracking().Where(x => x.Id == emp.OrganizationId.Value).Select(x => x.Name).FirstOrDefaultAsync(ct) ?? "—"
            : "—";
        var unitName = emp.OrganizationUnitId.HasValue
            ? await db.OrganizationUnits.AsNoTracking().Where(x => x.Id == emp.OrganizationUnitId.Value).Select(x => x.Name).FirstOrDefaultAsync(ct) ?? "—"
            : "—";
        var posTitle = emp.PositionId.HasValue
            ? await db.Positions.AsNoTracking().Where(x => x.Id == emp.PositionId.Value).Select(x => x.Title).FirstOrDefaultAsync(ct) ?? "—"
            : "—";

        var profile = new SelfCareProfileDto(
            emp.Id, emp.EmpCode, emp.FullName, emp.Email, emp.Phone, emp.DateOfBirth, emp.Gender, emp.Address,
            orgName, unitName, posTitle, emp.EmploymentType, emp.HireDate, emp.Status);

        var attendanceRes = await sender.Send(new GetMyAttendanceStatusQuery(normalized), ct);
        var attendance = attendanceRes.IsSuccess ? attendanceRes.Value : null;

        var balances = (await db.LeaveBalances.AsNoTracking()
            .Where(x => x.EmployeeId == emp.Id)
            .OrderByDescending(x => x.Year).ThenBy(x => x.LeaveType)
            .ToListAsync(ct))
            .Select(x => new LeaveBalanceDto(x.EmployeeId, x.LeaveType, x.Year, x.EntitledDays, x.CarriedDays, x.UsedDays, x.AvailableDays))
            .ToList();

        var leaves = await db.LeaveRequests.AsNoTracking()
            .Where(x => x.EmployeeId == emp.Id)
            .OrderByDescending(x => x.StartDate)
            .Take(50)
            .Select(l => new LeaveRequestDto(l.Id, l.EmployeeId, emp.FullName, l.LeaveType, l.StartDate, l.EndDate, l.Status))
            .ToListAsync(ct);

        var benefits = await db.BenefitEnrollments.AsNoTracking()
            .Where(x => x.EmployeeId == emp.Id && x.IsActive)
            .OrderByDescending(x => x.EffectiveDate)
            .Select(b => new BenefitEnrollmentDto(b.Id, b.EmployeeId, emp.FullName, b.PlanName, b.EmployerContribution, b.EmployeeContribution, b.EffectiveDate, b.IsActive))
            .ToListAsync(ct);

        var updateRequests = await db.ProfileUpdateRequests.AsNoTracking()
            .Where(x => x.EmployeeId == emp.Id)
            .OrderByDescending(x => x.CreatedAt)
            .Take(50)
            .Select(r => new ProfileUpdateRequestDto(r.Id, r.EmployeeId, emp.FullName, r.FieldName, r.CurrentValue, r.RequestedValue, r.Reason, r.Status, r.ReviewedBy, r.ReviewedAt, r.ReviewNotes))
            .ToListAsync(ct);

        return new SelfCarePortalDto(profile, attendance, balances, leaves, benefits, updateRequests);
    }
}

public sealed record SubmitMyLeaveCommand(string IdentityUserId, string LeaveType, DateOnly StartDate, DateOnly EndDate) : ICommand<LeaveRequestDto>;

public sealed class SubmitMyLeaveHandler(
    IHrDbContext db,
    ITenantContext tenantContext) : IRequestHandler<SubmitMyLeaveCommand, Result<LeaveRequestDto>>
{
    public async Task<Result<LeaveRequestDto>> Handle(SubmitMyLeaveCommand request, CancellationToken ct)
    {
        var normalized = request.IdentityUserId.Trim();
        var emp = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.IdentityUserId == normalized, ct);
        if (emp is null)
            return Error.NotFound("hr.selfcare.employee_not_linked", "Your login is not linked to an employee profile.");

        var res = LeaveRequest.Submit(tenantContext.TenantId, emp.Id, request.LeaveType, request.StartDate, request.EndDate);
        if (res.IsFailure) return res.Error;

        var leave = res.Value;
        db.LeaveRequests.Add(leave);
        await db.SaveChangesAsync(ct);
        return new LeaveRequestDto(leave.Id, leave.EmployeeId, emp.FullName, leave.LeaveType, leave.StartDate, leave.EndDate, leave.Status);
    }
}

public sealed record SubmitProfileUpdateRequestCommand(
    string IdentityUserId,
    string FieldName,
    string RequestedValue,
    string Reason) : ICommand<ProfileUpdateRequestDto>;

public sealed class SubmitProfileUpdateRequestHandler(
    IHrDbContext db,
    ITenantContext tenantContext) : IRequestHandler<SubmitProfileUpdateRequestCommand, Result<ProfileUpdateRequestDto>>
{
    public async Task<Result<ProfileUpdateRequestDto>> Handle(SubmitProfileUpdateRequestCommand request, CancellationToken ct)
    {
        var normalized = request.IdentityUserId.Trim();
        var emp = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.IdentityUserId == normalized, ct);
        if (emp is null)
            return Error.NotFound("hr.selfcare.employee_not_linked", "Your login is not linked to an employee profile.");

        var currentVal = request.FieldName.Trim().ToUpperInvariant() switch
        {
            "FULLNAME" => emp.FullName,
            "EMAIL" => emp.Email,
            "PHONE" => emp.Phone,
            "ADDRESS" => emp.Address,
            "GENDER" => emp.Gender,
            _ => string.Empty
        };

        var created = ProfileUpdateRequest.Submit(tenantContext.TenantId, emp.Id, request.FieldName, currentVal, request.RequestedValue, request.Reason);
        if (created.IsFailure) return created.Error;

        db.ProfileUpdateRequests.Add(created.Value);
        await db.SaveChangesAsync(ct);
        var r = created.Value;
        return new ProfileUpdateRequestDto(r.Id, r.EmployeeId, emp.FullName, r.FieldName, r.CurrentValue, r.RequestedValue, r.Reason, r.Status, r.ReviewedBy, r.ReviewedAt, r.ReviewNotes);
    }
}

public sealed record GetProfileUpdateRequestsQuery : IQuery<IReadOnlyList<ProfileUpdateRequestDto>>;

public sealed class GetProfileUpdateRequestsHandler(IHrDbContext db)
    : IRequestHandler<GetProfileUpdateRequestsQuery, Result<IReadOnlyList<ProfileUpdateRequestDto>>>
{
    public async Task<Result<IReadOnlyList<ProfileUpdateRequestDto>>> Handle(GetProfileUpdateRequestsQuery request, CancellationToken ct)
    {
        var items = await db.ProfileUpdateRequests.AsNoTracking().OrderByDescending(x => x.CreatedAt).Take(100).ToListAsync(ct);
        var emps = await db.Employees.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.FullName, ct);
        return items.Select(r => new ProfileUpdateRequestDto(
            r.Id, r.EmployeeId, emps.GetValueOrDefault(r.EmployeeId, string.Empty),
            r.FieldName, r.CurrentValue, r.RequestedValue, r.Reason, r.Status, r.ReviewedBy, r.ReviewedAt, r.ReviewNotes)).ToList();
    }
}

public sealed record ReviewProfileUpdateRequestCommand(Guid RequestId, bool Approve, string? ReviewNotes = null) : ICommand;

public sealed class ReviewProfileUpdateRequestHandler(
    IHrDbContext db,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    ITenantAccessContract tenantAccess) : IRequestHandler<ReviewProfileUpdateRequestCommand, Result>
{
    public async Task<Result> Handle(ReviewProfileUpdateRequestCommand request, CancellationToken ct)
    {
        var item = await db.ProfileUpdateRequests.FirstOrDefaultAsync(x => x.Id == request.RequestId, ct);
        if (item is null) return Error.NotFound("hr.selfcare.request_not_found", "Profile update request not found.");

        var makerCheckerEnabled = await tenantAccess.IsMakerCheckerEnabledAsync(tenantContext.TenantId, ct);
        var dual = MakerCheckerPolicy.EnsureDualControl(makerCheckerEnabled, item.CreatedBy, currentUser.UserId, "reviewing");
        if (dual.IsFailure) return dual;

        var decision = item.Decide(request.Approve, currentUser.UserId, clock.UtcNow, request.ReviewNotes);
        if (decision.IsFailure) return decision;

        if (request.Approve)
        {
            var emp = await db.Employees.FirstOrDefaultAsync(e => e.Id == item.EmployeeId, ct);
            if (emp is not null)
            {
                var fullName = item.FieldName.Equals("FullName", StringComparison.OrdinalIgnoreCase) ? item.RequestedValue : emp.FullName;
                var email = item.FieldName.Equals("Email", StringComparison.OrdinalIgnoreCase) ? item.RequestedValue : emp.Email;
                var phone = item.FieldName.Equals("Phone", StringComparison.OrdinalIgnoreCase) ? item.RequestedValue : emp.Phone;
                var gender = item.FieldName.Equals("Gender", StringComparison.OrdinalIgnoreCase) ? item.RequestedValue : emp.Gender;
                var address = item.FieldName.Equals("Address", StringComparison.OrdinalIgnoreCase) ? item.RequestedValue : emp.Address;
                var upd = emp.UpdatePersonalDetails(fullName, email, phone, emp.DateOfBirth, gender, address);
                if (upd.IsFailure) return upd;
            }
        }

        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}
