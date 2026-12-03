using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Identity.Domain.Users;

public sealed class UserRole : Entity
{
    private UserRole()
    {
    }

    internal UserRole(Guid userId, Guid roleId)
    {
        UserId = userId;
        RoleId = roleId;
    }

    public Guid UserId { get; private set; }
    public Guid RoleId { get; private set; }
}

public sealed class AppUser : AggregateRoot, IAuditable
{
    private readonly List<UserRole> _roles = [];

    private AppUser()
    {
    }

    public string Email { get; private set; } = string.Empty;
    public string DisplayName { get; private set; } = string.Empty;
    public string? ExternalSubjectId { get; private set; }
    public bool IsActive { get; private set; } = true;

    public IReadOnlyCollection<UserRole> Roles => _roles.AsReadOnly();

    public static Result<AppUser> Create(
        Guid tenantId,
        string email,
        string displayName,
        string? externalSubjectId = null)
    {
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@', StringComparison.Ordinal))
        {
            return Error.Validation("identity.user.email_invalid", "A valid email address is required.");
        }

        if (string.IsNullOrWhiteSpace(displayName))
        {
            return Error.Validation("identity.user.name_required", "Display name is required.");
        }

        var user = new AppUser
        {
            Email = email.Trim().ToLowerInvariant(),
            DisplayName = displayName.Trim(),
            ExternalSubjectId = externalSubjectId?.Trim(),
            IsActive = true
        };
        user.AssignTenant(tenantId);

        return user;
    }

    public Result AssignRole(Guid roleId)
    {
        if (roleId == Guid.Empty)
        {
            return Error.Validation("identity.user.role_required", "Role ID is required.");
        }

        if (_roles.Any(r => r.RoleId == roleId))
        {
            return Error.Conflict("identity.user.role_already_assigned", "User already holds this role.");
        }

        _roles.Add(new UserRole(Id, roleId));
        return Result.Success();
    }

    public void RemoveRole(Guid roleId) => _roles.RemoveAll(r => r.RoleId == roleId);
    public void Deactivate() => IsActive = false;
    public void Activate() => IsActive = true;
}
