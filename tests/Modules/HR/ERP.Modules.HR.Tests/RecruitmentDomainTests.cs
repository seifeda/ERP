using ERP.Modules.HR.Domain.People;
using Shouldly;
using Xunit;

namespace ERP.Modules.HR.Tests;

public sealed class RecruitmentDomainTests
{
    private static readonly Guid TenantId = Guid.CreateVersion7();

    [Fact]
    public void VacancyCannotBeCreatedUntilRequestIsApproved()
    {
        var position = Position.Create(TenantId, Guid.CreateVersion7(), Guid.CreateVersion7(), null, null,
            "DEV", "Developer", "", "", 2, new DateOnly(2026, 1, 1), null).Value;
        var request = VacancyRequest.Submit(TenantId, position.Id, 1, "New product team", new DateOnly(2027, 1, 1)).Value;

        var denied = Vacancy.Create(TenantId, request, position, "VAC-1", "Build product features", new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 31));
        denied.IsFailure.ShouldBeTrue();
        request.Decide(true).IsSuccess.ShouldBeTrue();
        var approved = Vacancy.Create(TenantId, request, position, "VAC-1", "Build product features", new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 31));
        approved.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void ApplicationCannotMoveBackwardsAfterInterview()
    {
        var app = JobApplication.Apply(TenantId, Guid.CreateVersion7(), Guid.CreateVersion7(), new DateOnly(2026, 12, 1)).Value;
        app.Advance(ApplicationStage.Screening, "Reviewed").IsSuccess.ShouldBeTrue();
        app.Advance(ApplicationStage.Interview, "Panel review").IsSuccess.ShouldBeTrue();

        app.Advance(ApplicationStage.Screening, "Move back").Error.Code.ShouldBe("hr.application.stage_invalid");
        app.Advance(ApplicationStage.Selected, "Strong interview").IsSuccess.ShouldBeTrue();
        app.Advance(ApplicationStage.Rejected, "Changed mind").Error.Code.ShouldBe("hr.application.stage_invalid");
    }

    [Fact]
    public void AcceptedOfferCanOnlyBeConvertedOnce()
    {
        var offer = JobOffer.Create(TenantId, Guid.CreateVersion7(), 50000, "etb", new DateOnly(2027, 1, 1), new DateOnly(2026, 12, 20)).Value;
        offer.Decide(true, new DateOnly(2026, 12, 7)).IsSuccess.ShouldBeTrue();
        offer.LinkEmployee(Guid.CreateVersion7()).IsSuccess.ShouldBeTrue();
        offer.LinkEmployee(Guid.CreateVersion7()).Error.Code.ShouldBe("hr.offer.conversion_invalid");
    }
}
