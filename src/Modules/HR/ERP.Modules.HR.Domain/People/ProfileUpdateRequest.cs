using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.HR.Domain.People;

public enum ProfileUpdateRequestStatus
{
    Pending = 1,
    Approved = 2,
    Rejected = 3
}

public sealed class ProfileUpdateRequest : AggregateRoot, IAuditable
{
    private ProfileUpdateRequest() { }

    public Guid EmployeeId { get; private set; }
    public string FieldName { get; private set; } = string.Empty;
    public string CurrentValue { get; private set; } = string.Empty;
    public string RequestedValue { get; private set; } = string.Empty;
    public string Reason { get; private set; } = string.Empty;
    public ProfileUpdateRequestStatus Status { get; private set; } = ProfileUpdateRequestStatus.Pending;
    public string? ReviewedBy { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }
    public string? ReviewNotes { get; private set; }

    public static Result<ProfileUpdateRequest> Submit(
        Guid tenantId,
        Guid employeeId,
        string fieldName,
        string currentValue,
        string requestedValue,
        string reason)
    {
        if (employeeId == Guid.Empty)
            return Error.Validation("hr.selfcare.employee_required", "Employee is required.");
        if (string.IsNullOrWhiteSpace(fieldName))
            return Error.Validation("hr.selfcare.field_required", "Select the profile field to update.");
        if (string.IsNullOrWhiteSpace(requestedValue))
            return Error.Validation("hr.selfcare.value_required", "Requested value is required.");
        if (string.IsNullOrWhiteSpace(reason))
            return Error.Validation("hr.selfcare.reason_required", "Provide a reason for the profile update request.");

        var entity = new ProfileUpdateRequest
        {
            EmployeeId = employeeId,
            FieldName = fieldName.Trim(),
            CurrentValue = currentValue.Trim(),
            RequestedValue = requestedValue.Trim(),
            Reason = reason.Trim(),
            Status = ProfileUpdateRequestStatus.Pending
        };
        entity.AssignTenant(tenantId);
        return entity;
    }

    public Result Decide(bool approve, string reviewerId, DateTimeOffset now, string? notes = null)
    {
        if (Status != ProfileUpdateRequestStatus.Pending)
            return Error.Conflict("hr.selfcare.already_reviewed", "This profile update request has already been reviewed.");

        Status = approve ? ProfileUpdateRequestStatus.Approved : ProfileUpdateRequestStatus.Rejected;
        ReviewedBy = reviewerId;
        ReviewedAt = now;
        ReviewNotes = notes?.Trim();
        return Result.Success();
    }
}
