using ERP.BuildingBlocks.Web;
using ERP.Modules.Identity.Application.Roles;
using ERP.Modules.Identity.Application.Tenants;
using ERP.Modules.Identity.Application.Users;
using ERP.Modules.Identity.Contracts;
using ERP.SharedKernel.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ERP.Modules.Identity.Infrastructure.Endpoints;

public static class IdentityEndpoints
{
    public static void MapIdentityEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/identity")
            .WithTags("Identity");

        group.MapGet("/tenants", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetTenantsQuery(), ct)).ToHttpResult())
            .WithName("GetTenants")
            .WithSummary("List tenants")
            .RequirePermission(IdentityPermissions.TenantsRead);

        group.MapPost("/tenants", async (CreateTenantCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/identity/tenants/{dto.Id}"))
            .WithName("CreateTenant")
            .WithSummary("Provision a tenant")
            .RequirePermission(IdentityPermissions.TenantsWrite);

        group.MapPut("/tenants/{id:guid}/config", async (Guid id, UpdateTenantConfigRequest body, ISender sender, CancellationToken ct) =>
            (await sender.Send(new UpdateTenantConfigCommand(id, body.MakerCheckerEnabled, body.EnabledModules), ct)).ToHttpResult())
            .WithName("UpdateTenantConfig")
            .WithSummary("Update enabled modules and maker-checker policy for a tenant")
            .RequirePermission(IdentityPermissions.TenantsWrite);

        group.MapGet("/roles", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetRolesQuery(), ct)).ToHttpResult())
            .WithName("GetRoles")
            .WithSummary("List roles and permissions")
            .RequirePermission(IdentityPermissions.RolesRead);

        group.MapPost("/roles", async (CreateRoleCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/identity/roles/{dto.Id}"))
            .WithName("CreateRole")
            .WithSummary("Create a role")
            .RequirePermission(IdentityPermissions.RolesWrite);

        group.MapGet("/users", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetUsersQuery(), ct)).ToHttpResult())
            .WithName("GetUsers")
            .WithSummary("List users")
            .RequirePermission(IdentityPermissions.UsersRead);

        group.MapPost("/users", async (CreateUserCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/identity/users/{dto.Id}"))
            .WithName("CreateUser")
            .WithSummary("Create a user")
            .RequirePermission(IdentityPermissions.UsersWrite);

        group.MapPost("/users/{id:guid}/roles", async (Guid id, AssignRoleRequest body, ISender sender, CancellationToken ct) =>
            (await sender.Send(new AssignRoleToUserCommand(id, body.RoleId), ct)).ToHttpResult())
            .WithName("AssignRoleToUser")
            .WithSummary("Assign a role to a user")
            .RequirePermission(IdentityPermissions.UsersWrite);
    }
}

public sealed record UpdateTenantConfigRequest(bool MakerCheckerEnabled, IReadOnlyList<string> EnabledModules);
public sealed record AssignRoleRequest(Guid RoleId);
