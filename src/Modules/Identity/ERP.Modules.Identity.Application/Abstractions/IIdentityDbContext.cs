using ERP.Modules.Identity.Domain.Roles;
using ERP.Modules.Identity.Domain.Tenants;
using ERP.Modules.Identity.Domain.Users;
using ERP.SharedKernel.Messaging;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Identity.Application.Abstractions;

public interface IIdentityDbContext
{
    DbSet<Tenant> Tenants { get; }
    DbSet<Role> Roles { get; }
    DbSet<AppUser> Users { get; }

    void StageIntegrationEvent(IIntegrationEvent integrationEvent);
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
