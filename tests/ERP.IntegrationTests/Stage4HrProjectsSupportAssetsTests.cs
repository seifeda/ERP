using System.Net;
using System.Net.Http.Json;
using ERP.Modules.Assets.Application.FixedAssets;
using ERP.Modules.Finance.Application.Invoices;
using ERP.Modules.Finance.Domain.Invoices;
using ERP.Modules.HR.Application.People;
using ERP.Modules.Projects.Application.Wbs;
using ERP.Modules.Support.Application.Tickets;
using Shouldly;
using Xunit;

namespace ERP.IntegrationTests;

public sealed class Stage4HrProjectsSupportAssetsTests(ErpWebFactory factory) : IClassFixture<ErpWebFactory>
{
    private sealed record IdDto(Guid Id);

    [Fact]
    public async Task HrPerformanceTrainingAndBenefits_WorkEndToEnd()
    {
        var client = factory.CreateClient();
        var emp = await (await client.PostAsJsonAsync("/api/v1/hr/employees", new
        {
            EmpCode = $"HR4-{Guid.NewGuid():N}"[..10],
            FullName = "Tigist Haile",
            Email = $"tigist-{Guid.NewGuid():N}@erp.local",
            BaseMonthlySalary = 5000m,
            HireDate = "2026-01-01"
        })).Content.ReadFromJsonAsync<IdDto>();

        var perfRes = await client.PostAsJsonAsync("/api/v1/hr/performance", new
        {
            EmployeeId = emp!.Id,
            ReviewPeriod = "2026-H2",
            ReviewerName = "VP Engineering",
            Rating = 4.6m,
            GoalsSummary = "Delivered ERP v2"
        });
        perfRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        var trRes = await client.PostAsJsonAsync("/api/v1/hr/training", new
        {
            EmployeeId = emp.Id,
            CourseName = "Cloud Architecture",
            Provider = "Internal Academy"
        });
        trRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var tr = await trRes.Content.ReadFromJsonAsync<TrainingEnrollmentDto>();
        (await client.PostAsync($"/api/v1/hr/training/{tr!.Id}/complete", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var benRes = await client.PostAsJsonAsync("/api/v1/hr/benefits", new
        {
            EmployeeId = emp.Id,
            PlanName = "Health Gold",
            EmployerContribution = 300m,
            EmployeeContribution = 75m,
            EffectiveDate = "2026-12-01"
        });
        benRes.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task EmployeeSelfCare_ProfileLeaveBenefitsAndUpdateRequestFlow_WorksEndToEnd()
    {
        var hrAdmin = factory.CreateClient();
        hrAdmin.DefaultRequestHeaders.Add("X-Dev-User", "hr-admin-sc");

        var empUserId = $"emp-self-{Guid.NewGuid():N}"[..16];
        var emp = await (await hrAdmin.PostAsJsonAsync("/api/v1/hr/employees", new
        {
            EmpCode = $"SC-{Guid.NewGuid():N}"[..10],
            FullName = "Meron SelfCare",
            Email = $"meron-{Guid.NewGuid():N}@erp.local",
            BaseMonthlySalary = 4200m,
            HireDate = "2026-01-01"
        })).Content.ReadFromJsonAsync<IdDto>();

        // Link employee to login identity & enroll a benefit
        (await hrAdmin.PutAsJsonAsync($"/api/v1/hr/employees/{emp!.Id}/identity-account", new { IdentityUserId = empUserId })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await hrAdmin.PostAsJsonAsync("/api/v1/hr/benefits", new
        {
            EmployeeId = emp.Id,
            PlanName = "Medical Plus",
            EmployerContribution = 250m,
            EmployeeContribution = 50m,
            EffectiveDate = "2026-01-01"
        })).StatusCode.ShouldBe(HttpStatusCode.Created);

        // Act as the employee (only Self-Care permissions)
        var empClient = factory.CreateClient();
        empClient.DefaultRequestHeaders.Add("X-Dev-User", empUserId);
        empClient.DefaultRequestHeaders.Add("X-Dev-Permissions", "hr.self_service.access,hr.attendance.self");

        // 1. Submit self-service leave request
        var leaveRes = await empClient.PostAsJsonAsync("/api/v1/hr/self-service/me/leaves", new
        {
            LeaveType = "Annual",
            StartDate = "2026-12-22",
            EndDate = "2026-12-24"
        });
        leaveRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        // 2. Submit profile update request (phone correction)
        var reqRes = await empClient.PostAsJsonAsync("/api/v1/hr/self-service/me/profile-requests", new
        {
            FieldName = "Phone",
            RequestedValue = "+251-911-555000",
            Reason = "New company mobile number"
        });
        reqRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var profileReq = await reqRes.Content.ReadFromJsonAsync<ProfileUpdateRequestDto>();
        profileReq.ShouldNotBeNull();

        // 3. HR approves the profile update request -> automatically updates employee phone!
        var reviewRes = await hrAdmin.PostAsJsonAsync($"/api/v1/hr/profile-requests/{profileReq.Id}/review", new
        {
            Approve = true,
            ReviewNotes = "Verified with IT"
        });
        reviewRes.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // 4. Fetch unified Self-Care portal and verify profile, leave, benefits, and approved request
        var portal = await empClient.GetFromJsonAsync<SelfCarePortalDto>("/api/v1/hr/self-service/me");
        portal.ShouldNotBeNull();
        portal.Profile.Phone.ShouldBe("+251-911-555000");
        portal.LeaveRequests.Count.ShouldBe(1);
        portal.Benefits.ShouldContain(b => b.PlanName == "Medical Plus");
        portal.ProfileUpdateRequests.ShouldContain(r => r.Id == profileReq.Id && r.Status == ERP.Modules.HR.Domain.People.ProfileUpdateRequestStatus.Approved);
    }

    [Fact]
    public async Task ProjectsWbsTasksTimeTrackingAndFinanceArBilling_WorkEndToEnd()
    {
        var client = factory.CreateClient();
        var proj = await (await client.PostAsJsonAsync("/api/v1/projects", new
        {
            Code = $"PRJ4-{Guid.NewGuid():N}"[..10],
            Name = "ERP Rollout",
            Budget = 25000m
        })).Content.ReadFromJsonAsync<IdDto>();

        var taskRes = await client.PostAsJsonAsync("/api/v1/projects/tasks", new
        {
            ProjectId = proj!.Id,
            Title = "Data Migration",
            AssigneeName = "Dawit",
            PlannedHours = 16m
        });
        taskRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var task = await taskRes.Content.ReadFromJsonAsync<IdDto>();

        var timeRes = await client.PostAsJsonAsync("/api/v1/projects/time", new
        {
            ProjectId = proj.Id,
            TaskId = task!.Id,
            ResourceName = "Dawit",
            WorkDate = "2026-12-14",
            Hours = 10m,
            HourlyRate = 150m,
            IsBillable = true
        });
        timeRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        var billRes = await client.PostAsJsonAsync($"/api/v1/projects/{proj.Id}/bill", new { CustomerName = "Rollout Client S4", Currency = "USD" });
        billRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var billed = await billRes.Content.ReadFromJsonAsync<ProjectBillingResultDto>();
        billed.ShouldNotBeNull();
        billed.TotalBilledAmount.ShouldBe(1500m);

        var arInvoices = await client.GetFromJsonAsync<List<InvoiceDto>>($"/api/v1/finance/invoices?type={(int)InvoiceType.Receivable}");
        arInvoices!.ShouldContain(i => i.Id == billed.FinanceInvoiceId && i.TotalAmount == 1500m);
    }

    [Fact]
    public async Task SupportKbWarrantiesDispatchAndAssetsMaintenanceDisposal_WorkEndToEnd()
    {
        var client = factory.CreateClient();

        // Support: KB, Warranty, Field Service
        (await client.PostAsJsonAsync("/api/v1/support/kb", new { Title = "Calibrating Sensor", Category = "Hardware", Body = "Step 1: Power cycle." })).StatusCode.ShouldBe(HttpStatusCode.Created);
        var kbList = await client.GetFromJsonAsync<List<KnowledgeArticleDto>>("/api/v1/support/kb?search=Sensor");
        kbList!.Count.ShouldBeGreaterThan(0);

        (await client.PostAsJsonAsync("/api/v1/support/warranties", new
        {
            SerialNumber = $"SN-{Guid.NewGuid():N}"[..12],
            CustomerName = "Retail Corp",
            ProductName = "CNC Router",
            StartDate = "2026-01-01",
            EndDate = "2027-01-01"
        })).StatusCode.ShouldBe(HttpStatusCode.Created);

        var fsRes = await client.PostAsJsonAsync("/api/v1/support/dispatch", new
        {
            CustomerName = "Retail Corp",
            TechnicianName = "Samuel Tech",
            SiteAddress = "Bole Industrial Park",
            ScheduledDate = "2026-12-18"
        });
        fsRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var fs = await fsRes.Content.ReadFromJsonAsync<IdDto>();
        (await client.PostAsync($"/api/v1/support/dispatch/{fs!.Id}/complete", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // Assets: Maintenance & Disposal
        var asset = await (await client.PostAsJsonAsync("/api/v1/assets", new
        {
            AssetTag = $"FA4-{Guid.NewGuid():N}"[..10],
            Name = "Forklift #4",
            Category = "Fleet",
            AcquisitionCost = 10000m,
            SalvageValue = 1000m,
            UsefulLifeMonths = 60,
            AcquiredAt = "2026-01-01"
        })).Content.ReadFromJsonAsync<IdDto>();

        var mwoRes = await client.PostAsJsonAsync("/api/v1/assets/maintenance", new
        {
            AssetId = asset!.Id,
            Description = "Hydraulic oil change",
            ScheduledDate = "2026-12-20",
            EstimatedCost = 200m
        });
        mwoRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var mwo = await mwoRes.Content.ReadFromJsonAsync<IdDto>();
        (await client.PostAsync($"/api/v1/assets/maintenance/{mwo!.Id}/complete", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var disposeRes = await client.PostAsJsonAsync($"/api/v1/assets/{asset.Id}/dispose", new { Proceeds = 11500m });
        disposeRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var disp = await disposeRes.Content.ReadFromJsonAsync<AssetDisposalResultDto>();
        disp.ShouldNotBeNull();
        disp.GainOrLoss.ShouldBe(1500m);
    }
}
