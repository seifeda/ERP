using ERP.Modules.HR.Domain.People;
using Shouldly;
using Xunit;

namespace ERP.Modules.HR.Tests;

public sealed class OrganizationDomainTests
{
    private static readonly Guid TenantId = Guid.CreateVersion7();

    [Fact]
    public void CreateOrganization_NormalizesCodeAndCurrency()
    {
        var result = Organization.Create(TenantId, "  acme ", "Acme Ltd", "etb");

        result.IsSuccess.ShouldBeTrue();
        result.Value.Code.ShouldBe("ACME");
        result.Value.CurrencyCode.ShouldBe("ETB");
        result.Value.TenantId.ShouldBe(TenantId);
    }

    [Fact]
    public void CreateOrganizationUnit_EndBeforeStart_ReturnsValidationError()
    {
        var result = OrganizationUnit.Create(TenantId, Guid.CreateVersion7(), null, "OPS", "Operations",
            OrganizationUnitType.Department, new DateOnly(2026, 2, 1), new DateOnly(2026, 1, 31));

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("hr.org_unit.invalid");
    }

    [Fact]
    public void RestructureOrganizationUnit_CannotSetSelfAsParent()
    {
        var unit = OrganizationUnit.Create(TenantId, Guid.CreateVersion7(), null, "OPS", "Operations",
            OrganizationUnitType.Department, new DateOnly(2026, 1, 1), null).Value;

        var result = unit.Restructure(unit.Id, "Operations", OrganizationUnitType.Department,
            new DateOnly(2026, 2, 1), null);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("hr.org_unit.invalid");
    }

    [Fact]
    public void CreateJobGrade_MaximumBelowMinimum_ReturnsValidationError()
    {
        var result = JobGrade.Create(TenantId, "G1", "Grade 1", 5000m, 4000m, "ETB");

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("hr.grade.invalid");
    }

    [Fact]
    public void CreatePosition_RequiresPositiveApprovedHeadcount()
    {
        var result = Position.Create(TenantId, Guid.CreateVersion7(), Guid.CreateVersion7(), null, null,
            "P1", "Analyst", "", "", 0, new DateOnly(2026, 1, 1), null);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("hr.position.invalid");
    }

    [Fact]
    public void OnboardEmployee_AssignmentAndPersonalDetailsAreRetained()
    {
        var organizationId = Guid.CreateVersion7(); var unitId = Guid.CreateVersion7(); var positionId = Guid.CreateVersion7();
        var result = Employee.Onboard(TenantId, "EMP-7", "Ada Example", "ada@example.test", 4200m,
            new DateOnly(2026, 1, 1), organizationId: organizationId, organizationUnitId: unitId,
            positionId: positionId, phone: "+251-555-0100", dateOfBirth: new DateOnly(1995, 6, 10),
            gender: "Female", address: "Addis Ababa", employmentType: EmploymentType.FixedTerm);

        result.IsSuccess.ShouldBeTrue();
        result.Value.PositionId.ShouldBe(positionId);
        result.Value.OrganizationUnitId.ShouldBe(unitId);
        result.Value.EmploymentType.ShouldBe(EmploymentType.FixedTerm);
        result.Value.Phone.ShouldBe("+251-555-0100");
    }

    [Fact]
    public void TerminateEmployee_BeforeHireDate_ReturnsValidationError()
    {
        var employee = Employee.Onboard(TenantId, "EMP-8", "Ada Example", "ada@example.test", 4200m,
            new DateOnly(2026, 1, 1)).Value;

        var result = employee.Terminate(new DateOnly(2025, 12, 31), "End of contract");

        result.IsFailure.ShouldBeTrue();
        employee.Status.ShouldBe(EmployeeStatus.Active);
    }

    [Fact]
    public void Position_AdjustOccupiedHeadcount_RejectsBeyondApprovedCapacity()
    {
        var position = Position.Create(TenantId, Guid.CreateVersion7(), Guid.CreateVersion7(), null, null,
            "P2", "Analyst", "", "", 1, new DateOnly(2026, 1, 1), null).Value;
        position.AdjustOccupiedHeadcount(1).IsSuccess.ShouldBeTrue();

        var result = position.AdjustOccupiedHeadcount(1);

        result.IsFailure.ShouldBeTrue();
        position.OccupiedHeadcount.ShouldBe(1);
    }
}
