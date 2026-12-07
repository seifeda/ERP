namespace ERP.Modules.HR.Contracts;

/// <summary>Stable read contract for the tenant's authoritative organization master.</summary>
public interface IOrganizationDirectory
{
    Task<IReadOnlyList<OrganizationUnitReference>> GetUnitsAsync(Guid? organizationId, CancellationToken cancellationToken);
}

public sealed record OrganizationUnitReference(Guid OrganizationId, Guid UnitId, Guid? ParentUnitId,
    string OrganizationCode, string UnitCode, string UnitName, string UnitType, DateOnly EffectiveFrom, DateOnly? EffectiveTo);
