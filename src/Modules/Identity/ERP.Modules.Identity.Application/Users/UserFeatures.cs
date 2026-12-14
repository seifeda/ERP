using ERP.Modules.Identity.Application.Abstractions;
using ERP.Modules.Identity.Contracts.Events;
using ERP.Modules.Identity.Domain.Users;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Identity.Application.Users;

public sealed record UserDto(
    Guid Id,
    string Email,
    string DisplayName,
    bool IsActive,
    IReadOnlyList<string> Roles);

public sealed record CreateUserCommand(
    string Email,
    string DisplayName,
    IReadOnlyList<Guid>? RoleIds = null) : ICommand<UserDto>;

public sealed class CreateUserValidator : AbstractValidator<CreateUserCommand>
{
    public CreateUserValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(200);
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(200);
    }
}

public sealed class CreateUserHandler(IIdentityDbContext db, ITenantContext tenantContext)
    : IRequestHandler<CreateUserCommand, Result<UserDto>>
{
    public async Task<Result<UserDto>> Handle(CreateUserCommand request, CancellationToken ct)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Email == email, ct))
        {
            return Error.Conflict("identity.user.duplicate_email", $"A user with email '{email}' already exists.");
        }

        var created = AppUser.Create(tenantContext.TenantId, email, request.DisplayName);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var user = created.Value;
        var roleNames = new List<string>();
        if (request.RoleIds is { Count: > 0 })
        {
            var roles = await db.Roles.Where(r => request.RoleIds.Contains(r.Id)).ToListAsync(ct);
            foreach (var role in roles)
            {
                user.AssignRole(role.Id);
                roleNames.Add(role.Name);
                db.StageIntegrationEvent(new UserAssignedToRole(tenantContext.TenantId, user.Id, role.Id, role.Name));
            }
        }

        db.Users.Add(user);
        await db.SaveChangesAsync(ct);

        return new UserDto(user.Id, user.Email, user.DisplayName, user.IsActive, roleNames);
    }
}

public sealed record GetUsersQuery : IQuery<IReadOnlyList<UserDto>>;

public sealed record AssignRoleToUserCommand(Guid UserId, Guid RoleId) : ICommand;

public sealed class AssignRoleToUserHandler(IIdentityDbContext db, ITenantContext tenantContext)
    : IRequestHandler<AssignRoleToUserCommand, Result>
{
    public async Task<Result> Handle(AssignRoleToUserCommand request, CancellationToken ct)
    {
        var user = await db.Users.Include(u => u.Roles).FirstOrDefaultAsync(u => u.Id == request.UserId, ct);
        if (user is null)
        {
            return Error.NotFound("identity.user.not_found", "User was not found.");
        }

        var role = await db.Roles.FirstOrDefaultAsync(r => r.Id == request.RoleId, ct);
        if (role is null)
        {
            return Error.NotFound("identity.role.not_found", "Role was not found.");
        }

        var res = user.AssignRole(role.Id);
        if (res.IsFailure)
        {
            return res;
        }

        db.StageIntegrationEvent(new UserAssignedToRole(tenantContext.TenantId, user.Id, role.Id, role.Name));
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed class GetUsersHandler(IIdentityDbContext db)
    : IRequestHandler<GetUsersQuery, Result<IReadOnlyList<UserDto>>>
{
    public async Task<Result<IReadOnlyList<UserDto>>> Handle(GetUsersQuery request, CancellationToken ct)
    {
        var users = await db.Users.AsNoTracking().Include(u => u.Roles).OrderBy(u => u.DisplayName).ToListAsync(ct);
        var roleMap = await db.Roles.AsNoTracking().ToDictionaryAsync(r => r.Id, r => r.Name, ct);

        return users.Select(u => new UserDto(
            u.Id,
            u.Email,
            u.DisplayName,
            u.IsActive,
            u.Roles.Select(ur => roleMap.GetValueOrDefault(ur.RoleId, ur.RoleId.ToString())).ToList()))
            .ToList();
    }
}
