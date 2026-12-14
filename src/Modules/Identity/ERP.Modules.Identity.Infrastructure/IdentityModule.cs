using ERP.BuildingBlocks;
using ERP.BuildingBlocks.Modules;
using ERP.Modules.Identity.Application.Abstractions;
using ERP.Modules.Identity.Application.Roles;
using ERP.Modules.Identity.Application.Tenants;
using ERP.Modules.Identity.Application.Users;
using ERP.Modules.Identity.Contracts;
using ERP.Modules.Identity.Infrastructure.Endpoints;
using ERP.Modules.Identity.Infrastructure.Persistence;
using ERP.Modules.Identity.Infrastructure.Services;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Modules;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.Modules.Identity.Infrastructure;

public sealed class IdentityModule : IModule
{
    public ModuleDescriptor Descriptor { get; } = new(
        Name: "Identity",
        Schema: "identity",
        BasePath: "/identity",
        Icon: "lock",
        Order: 90,
        Navigation:
        [
            new("Users", "/identity/users", IdentityPermissions.UsersRead),
            new("Roles & permissions", "/identity/roles", IdentityPermissions.RolesRead),
            new("Tenants", "/identity/tenants", IdentityPermissions.TenantsRead)
        ]);

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<IdentityDbContext>(configuration, "identity");
        services.AddScoped<IIdentityDbContext>(sp => sp.GetRequiredService<IdentityDbContext>());

        services.AddValidatorsFromAssemblyContaining<CreateTenantValidator>();

        services.AddScoped<IRequestHandler<CreateTenantCommand, Result<TenantDto>>, CreateTenantHandler>();
        services.AddScoped<IRequestHandler<UpdateTenantConfigCommand, Result<TenantDto>>, UpdateTenantConfigHandler>();
        services.AddScoped<IRequestHandler<GetTenantsQuery, Result<IReadOnlyList<TenantDto>>>, GetTenantsHandler>();

        services.AddScoped<IRequestHandler<CreateRoleCommand, Result<RoleDto>>, CreateRoleHandler>();
        services.AddScoped<IRequestHandler<GetRolesQuery, Result<IReadOnlyList<RoleDto>>>, GetRolesHandler>();

        services.AddScoped<IRequestHandler<CreateUserCommand, Result<UserDto>>, CreateUserHandler>();
        services.AddScoped<IRequestHandler<AssignRoleToUserCommand, Result>, AssignRoleToUserHandler>();
        services.AddScoped<IRequestHandler<GetUsersQuery, Result<IReadOnlyList<UserDto>>>, GetUsersHandler>();

        services.AddScoped<ITenantAccessContract, TenantAccessContractService>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) =>
        endpoints.MapIdentityEndpoints();
}
