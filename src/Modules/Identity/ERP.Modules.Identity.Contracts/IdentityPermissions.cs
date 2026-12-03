namespace ERP.Modules.Identity.Contracts;

public static class IdentityPermissions
{
    public const string TenantsRead = "identity.tenants.read";
    public const string TenantsWrite = "identity.tenants.write";
    public const string UsersRead = "identity.users.read";
    public const string UsersWrite = "identity.users.write";
    public const string RolesRead = "identity.roles.read";
    public const string RolesWrite = "identity.roles.write";
}

public sealed record PermissionDefinition(string Code, string Module, string Description);
