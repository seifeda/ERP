using ERP.Modules.Identity.Application.Abstractions;
using ERP.Modules.Identity.Domain.Roles;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Identity.Application.Roles;

public sealed record RoleDto(Guid Id, string Name, string? Description, IReadOnlyList<string> Permissions);

public sealed record CreateRoleCommand(
    string Name,
    string? Description,
    IReadOnlyList<string> Permissions) : ICommand<RoleDto>;

public sealed class CreateRoleValidator : AbstractValidator<CreateRoleCommand>
{
    public CreateRoleValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
    }
}

public sealed class CreateRoleHandler(IIdentityDbContext db, ITenantContext tenantContext)
    : IRequestHandler<CreateRoleCommand, Result<RoleDto>>
{
    public async Task<Result<RoleDto>> Handle(CreateRoleCommand request, CancellationToken ct)
    {
        var name = request.Name.Trim();
        if (await db.Roles.AnyAsync(r => r.Name == name, ct))
        {
            return Error.Conflict("identity.role.duplicate", $"Role '{name}' already exists.");
        }

        var created = Role.Create(tenantContext.TenantId, name, request.Description, request.Permissions);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var role = created.Value;
        db.Roles.Add(role);
        await db.SaveChangesAsync(ct);

        return new RoleDto(role.Id, role.Name, role.Description, role.Permissions.ToList());
    }
}

public sealed record GetRolesQuery : IQuery<IReadOnlyList<RoleDto>>;

public sealed class GetRolesHandler(IIdentityDbContext db)
    : IRequestHandler<GetRolesQuery, Result<IReadOnlyList<RoleDto>>>
{
    public async Task<Result<IReadOnlyList<RoleDto>>> Handle(GetRolesQuery request, CancellationToken ct)
    {
        var roles = await db.Roles.AsNoTracking().OrderBy(r => r.Name).ToListAsync(ct);
        return roles.Select(r => new RoleDto(r.Id, r.Name, r.Description, r.Permissions.ToList())).ToList();
    }
}
