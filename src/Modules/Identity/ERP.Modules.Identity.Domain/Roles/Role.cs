using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Identity.Domain.Roles;

public sealed class Role : AggregateRoot, IAuditable
{
    private readonly List<string> _permissions = [];

    private Role()
    {
    }

    public string Name { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public IReadOnlyCollection<string> Permissions => _permissions.AsReadOnly();

    public static Result<Role> Create(Guid tenantId, string name, string? description, IEnumerable<string>? permissions = null)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return Error.Validation("identity.role.name_required", "Role name is required.");
        }

        var role = new Role
        {
            Name = name.Trim(),
            Description = description?.Trim()
        };
        role.AssignTenant(tenantId);

        if (permissions is not null)
        {
            role.SetPermissions(permissions);
        }

        return role;
    }

    public void SetPermissions(IEnumerable<string> permissions)
    {
        _permissions.Clear();
        foreach (var p in permissions
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim().ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            _permissions.Add(p);
        }
    }
}
