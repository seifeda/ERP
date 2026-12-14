using ERP.Modules.HR.Application.Abstractions;
using ERP.Modules.HR.Contracts;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.HR.Infrastructure.Services;

public sealed class OrganizationDirectory(IHrDbContext db) : IOrganizationDirectory
{
    public async Task<IReadOnlyList<OrganizationUnitReference>> GetUnitsAsync(Guid? organizationId, CancellationToken cancellationToken)
    {
        var query = from unit in db.OrganizationUnits.AsNoTracking()
                    join organization in db.Organizations.AsNoTracking() on unit.OrganizationId equals organization.Id
                    where organizationId == null || organization.Id == organizationId
                    orderby organization.Code, unit.Code
                    select new OrganizationUnitReference(organization.Id, unit.Id, unit.ParentUnitId,
                        organization.Code, unit.Code, unit.Name, unit.Type.ToString(), unit.EffectiveFrom, unit.EffectiveTo);
        return await query.ToListAsync(cancellationToken);
    }
}
