using ERP.BuildingBlocks.Web;
using ERP.Modules.HR.Application.People;
using ERP.Modules.HR.Application.Organization;
using ERP.Modules.HR.Contracts;
using ERP.Modules.HR.Domain.People;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ERP.Modules.HR.Infrastructure.Endpoints;

public static class HrEndpoints
{
    public static void MapHrEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/hr").WithTags("HR");

        var org = group.MapGroup("/organization").WithTags("HR Organization");
        org.MapGet("/structure", async (Guid? organizationId, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetOrganizationStructureQuery(organizationId), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.OrganizationRead).WithName("GetHrOrganizationStructure").WithSummary("Get organizations, hierarchy, grades, positions, and recent structure history.");
        org.MapPost("/organizations", async (CreateOrganizationCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(x => $"/api/v1/hr/organization/organizations/{x.Id}"))
            .RequirePermission(HrPermissions.OrganizationWrite).WithName("CreateHrOrganization").WithSummary("Create an organization in the tenant organization master.");
        org.MapPost("/units", async (CreateOrganizationUnitCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(x => $"/api/v1/hr/organization/units/{x.Id}"))
            .RequirePermission(HrPermissions.OrganizationWrite).WithName("CreateHrOrganizationUnit").WithSummary("Create an effective-dated organization unit.");
        org.MapPut("/units/{id:guid}", async (Guid id, RestructureOrganizationUnitRequest request, ISender sender, CancellationToken ct) =>
            (await sender.Send(new RestructureOrganizationUnitCommand(id, request.ParentUnitId, request.Name, request.Type,
                request.EffectiveDate, request.EffectiveTo, request.Reason), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.OrganizationWrite).WithName("RestructureHrOrganizationUnit").WithSummary("Restructure an organization unit and append its history.");
        org.MapPost("/job-grades", async (CreateJobGradeCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(x => $"/api/v1/hr/organization/job-grades/{x.Id}"))
            .RequirePermission(HrPermissions.OrganizationWrite).WithName("CreateHrJobGrade").WithSummary("Create a job grade and salary scale.");
        org.MapPost("/positions", async (CreatePositionCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(x => $"/api/v1/hr/organization/positions/{x.Id}"))
            .RequirePermission(HrPermissions.OrganizationWrite).WithName("CreateHrPosition").WithSummary("Create a position allocated to an organization unit.");

        group.MapGet("/employees", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetEmployeesQuery(), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.EmployeeSensitiveRead);

        group.MapPost("/employees", async (OnboardEmployeeCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/hr/employees/{dto.Id}"))
            .RequirePermission(HrPermissions.EmployeesWrite);

        group.MapGet("/employees/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetEmployeeProfileQuery(id), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.EmployeeSensitiveRead).WithName("GetHrEmployeeProfile").WithSummary("Get an employee record and its employment, compensation, qualification, and document history.");
        group.MapPut("/employees/{id:guid}/personal-details", async (Guid id, UpdateEmployeePersonalDetailsRequest request, ISender sender, CancellationToken ct) =>
            (await sender.Send(new UpdateEmployeePersonalDetailsCommand(id, request.FullName, request.Email, request.Phone,
                request.DateOfBirth, request.Gender, request.Address), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.EmployeeSensitiveWrite).WithName("UpdateHrEmployeePersonalDetails").WithSummary("Update an employee's permitted personal details.");
        group.MapPut("/employees/{id:guid}/identity-account", async (Guid id, LinkEmployeeIdentityRequest request, ISender sender, CancellationToken ct) =>
            (await sender.Send(new LinkEmployeeIdentityCommand(id, request.IdentityUserId), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.EmployeeEmploymentWrite).WithName("LinkHrEmployeeIdentity").WithSummary("Link an employee profile to one tenant identity user for self-service.");
        group.MapPost("/employees/{id:guid}/assignments", async (Guid id, ChangeEmployeeAssignmentRequest request, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ChangeEmployeeAssignmentCommand(id, request.OrganizationId, request.OrganizationUnitId, request.PositionId,
                request.EmploymentType, request.ChangeType, request.EffectiveDate, request.Reason), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.EmployeeEmploymentWrite).WithName("ChangeHrEmployeeAssignment").WithSummary("Transfer or promote an employee and append effective-dated history.");
        group.MapPost("/employees/{id:guid}/compensation", async (Guid id, ChangeEmployeeCompensationRequest request, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ChangeEmployeeCompensationCommand(id, request.MonthlySalary, request.CurrencyCode,
                request.EffectiveDate, request.Reason), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.EmployeeCompensationWrite).WithName("ChangeHrEmployeeCompensation").WithSummary("Record an effective-dated salary change.");
        group.MapPost("/employees/{id:guid}/termination", async (Guid id, TerminateEmployeeRequest request, ISender sender, CancellationToken ct) =>
            (await sender.Send(new TerminateEmployeeCommand(id, request.TerminationDate, request.Reason), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.EmployeeEmploymentWrite).WithName("TerminateHrEmployee").WithSummary("Terminate employment and close the employee's position assignment.");
        group.MapPost("/employees/{id:guid}/qualifications", async (Guid id, AddQualificationRequest request, ISender sender, CancellationToken ct) =>
            (await sender.Send(new AddQualificationCommand(id, request.QualificationType, request.Institution, request.Award,
                request.DateAwarded, request.ExpiresOn, request.Reference), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.EmployeeSensitiveWrite).WithName("AddHrEmployeeQualification").WithSummary("Record an employee qualification or certification.");
        group.MapPost("/employees/{id:guid}/work-experience", async (Guid id, AddWorkExperienceRequest request, ISender sender, CancellationToken ct) =>
            (await sender.Send(new AddWorkExperienceCommand(id, request.Employer, request.JobTitle, request.StartDate, request.EndDate, request.Description), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.EmployeeSensitiveWrite).WithName("AddHrEmployeeWorkExperience").WithSummary("Record prior employment experience.");
        group.MapPost("/employees/{id:guid}/emergency-contacts", async (Guid id, AddEmergencyContactRequest request, ISender sender, CancellationToken ct) =>
            (await sender.Send(new AddEmergencyContactCommand(id, request.Name, request.Relationship, request.Phone, request.Email), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.EmployeeSensitiveWrite).WithName("AddHrEmployeeEmergencyContact").WithSummary("Add an employee emergency contact.");
        group.MapPost("/employees/{id:guid}/documents", async (Guid id, RegisterEmployeeDocumentRequest request, ISender sender, CancellationToken ct) =>
            (await sender.Send(new RegisterEmployeeDocumentCommand(id, request.DocumentType, request.FileName, request.StorageKey, request.ExpiresOn), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.EmployeeSensitiveWrite).WithName("RegisterHrEmployeeDocument").WithSummary("Register employee document metadata and protected storage key.");
        group.MapPost("/employees/{id:guid}/contracts", async (Guid id, AddEmployeeContractRequest request, ISender sender, CancellationToken ct) =>
            (await sender.Send(new AddEmployeeContractCommand(id, request.ContractNumber, request.ContractType, request.StartDate,
                request.EndDate, request.DocumentStorageKey), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.EmployeeSensitiveWrite).WithName("AddHrEmployeeContract").WithSummary("Record an employee employment contract.");
        group.MapPost("/employees/{id:guid}/disciplinary-actions", async (Guid id, AddDisciplinaryActionRequest request, ISender sender, CancellationToken ct) =>
            (await sender.Send(new AddDisciplinaryActionCommand(id, request.ActionType, request.Description, request.DecisionDate,
                request.ReviewDate, request.Outcome), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.EmployeeSensitiveWrite).WithName("AddHrEmployeeDisciplinaryAction").WithSummary("Record an audited disciplinary decision.");

        group.MapGet("/leaves", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetLeavesQuery(), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.EmployeesRead);

        group.MapPost("/leaves", async (SubmitLeaveCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/hr/leaves/{dto.Id}"))
            .RequirePermission(HrPermissions.EmployeesRead);

        group.MapPost("/leaves/{id:guid}/approve", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ApproveLeaveCommand(id), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.LeavesApprove);
        group.MapPost("/leaves/{id:guid}/reject", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new RejectLeaveCommand(id), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.LeavesApprove).WithName("RejectHrLeave");

        group.MapGet("/leave-balances", async (Guid? employeeId, int? year, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetLeaveBalancesQuery(employeeId, year), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.AttendanceRead).WithName("GetHrLeaveBalances");
        group.MapPost("/leave-balances", async (ConfigureLeaveBalanceCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(x => $"/api/v1/hr/leave-balances?employeeId={x.EmployeeId}&year={x.Year}"))
            .RequirePermission(HrPermissions.AttendanceWrite).WithName("ConfigureHrLeaveBalance");
        group.MapGet("/attendance", async (DateOnly from, DateOnly to, Guid? employeeId, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetAttendanceQuery(from, to, employeeId), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.AttendanceRead).WithName("GetHrAttendance");
        group.MapGet("/attendance/policy", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetAttendancePolicyQuery(), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.AttendanceRead).WithName("GetHrAttendancePolicy");
        group.MapPut("/attendance/policy", async (ConfigureAttendancePolicyCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToHttpResult())
            .RequirePermission(HrPermissions.AttendancePolicyWrite).WithName("ConfigureHrAttendancePolicy");
        group.MapGet("/shifts/patterns", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetShiftPatternsQuery(), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.AttendanceRead).WithName("GetHrShiftPatterns");
        group.MapGet("/shifts/assignments", async (Guid? employeeId, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetShiftAssignmentsQuery(employeeId), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.AttendanceRead).WithName("GetHrShiftAssignments");
        group.MapGet("/attendance/me", async (ICurrentUser currentUser, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetMyAttendanceStatusQuery(currentUser.UserId), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.AttendanceSelf).WithName("GetMyHrAttendance");
        group.MapPost("/attendance/me/clock-in", async (ICurrentUser currentUser, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ClockInForMeCommand(currentUser.UserId), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.AttendanceSelf).WithName("ClockInForMe");
        group.MapPost("/attendance/me/clock-out", async (ICurrentUser currentUser, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ClockOutForMeCommand(currentUser.UserId), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.AttendanceSelf).WithName("ClockOutForMe");
        group.MapPost("/attendance/clock-in", async (ClockInCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(x => $"/api/v1/hr/attendance/{x.Id}"))
            .RequirePermission(HrPermissions.AttendanceWrite).WithName("HrClockIn").WithSummary("Record a manual, mobile GPS, or external time-clock check-in.");
        group.MapPost("/attendance/clock-out", async (ClockOutCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToHttpResult())
            .RequirePermission(HrPermissions.AttendanceWrite).WithName("HrClockOut");
        group.MapGet("/absence-trends", async (DateOnly from, DateOnly to, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetAbsenceTrendQuery(from, to), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.AttendanceRead).WithName("GetHrAbsenceTrends");
        group.MapPost("/shifts", async (CreateShiftPatternCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(id => $"/api/v1/hr/shifts/{id}"))
            .RequirePermission(HrPermissions.ShiftsWrite).WithName("CreateHrShiftPattern");
        group.MapPost("/shifts/assignments", async (AssignShiftCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(id => $"/api/v1/hr/shifts/assignments/{id}"))
            .RequirePermission(HrPermissions.ShiftsWrite).WithName("AssignHrShift");
        group.MapPost("/shifts/swaps", async (RequestShiftSwapCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(id => $"/api/v1/hr/shifts/swaps/{id}"))
            .RequirePermission(HrPermissions.AttendanceWrite).WithName("RequestHrShiftSwap");
        group.MapPost("/shifts/swaps/{id:guid}/decision", async (Guid id, DecideOvertimeRequest request, ISender sender, CancellationToken ct) =>
            (await sender.Send(new DecideShiftSwapCommand(id, request.Approve), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.ShiftSwapApprove).WithName("DecideHrShiftSwap");
        group.MapPost("/overtime", async (SubmitOvertimeCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(id => $"/api/v1/hr/overtime/{id}"))
            .RequirePermission(HrPermissions.AttendanceWrite).WithName("SubmitHrOvertime");
        group.MapPost("/overtime/{id:guid}/decision", async (Guid id, DecideOvertimeRequest request, ISender sender, CancellationToken ct) =>
            (await sender.Send(new DecideOvertimeCommand(id, request.Approve), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.OvertimeApprove).WithName("DecideHrOvertime");
        group.MapPost("/flexible-work", async (RequestFlexibleWorkCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(id => $"/api/v1/hr/flexible-work/{id}"))
            .RequirePermission(HrPermissions.AttendanceWrite).WithName("RequestHrFlexibleWork");
        group.MapPost("/flexible-work/{id:guid}/decision", async (Guid id, DecideOvertimeRequest request, ISender sender, CancellationToken ct) =>
            (await sender.Send(new DecideFlexibleWorkCommand(id, request.Approve), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.FlexibleWorkApprove).WithName("DecideHrFlexibleWork");

        group.MapGet("/recruitment/vacancies", async (bool? publishedOnly, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetVacanciesQuery(publishedOnly ?? false), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.RecruitmentRead).WithName("GetHrVacancies");
        group.MapPost("/recruitment/vacancy-requests", async (SubmitVacancyRequestCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(id => $"/api/v1/hr/recruitment/vacancy-requests/{id}"))
            .RequirePermission(HrPermissions.RecruitmentWrite).WithName("SubmitHrVacancyRequest");
        group.MapGet("/recruitment/vacancy-requests", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetVacancyRequestsQuery(), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.RecruitmentRead).WithName("GetHrVacancyRequests");
        group.MapPost("/recruitment/vacancy-requests/{id:guid}/decision", async (Guid id, DecideOvertimeRequest request, ISender sender, CancellationToken ct) =>
            (await sender.Send(new DecideVacancyRequestCommand(id, request.Approve), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.RecruitmentApprove).WithName("DecideHrVacancyRequest");
        group.MapPost("/recruitment/vacancies", async (CreateVacancyCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(x => $"/api/v1/hr/recruitment/vacancies/{x.Id}"))
            .RequirePermission(HrPermissions.RecruitmentWrite).WithName("CreateHrVacancy");
        group.MapPost("/recruitment/vacancies/{id:guid}/publish", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new PublishVacancyCommand(id), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.RecruitmentApprove).WithName("PublishHrVacancy");
        group.MapPost("/recruitment/applications", async (ApplyToVacancyCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(id => $"/api/v1/hr/recruitment/applications/{id}"))
            .RequirePermission(HrPermissions.RecruitmentWrite).WithName("ApplyToHrVacancy");
        group.MapGet("/recruitment/applications", async (Guid? vacancyId, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetApplicationsQuery(vacancyId), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.RecruitmentRead).WithName("GetHrApplications");
        group.MapPut("/recruitment/applications/{id:guid}/stage", async (Guid id, SetApplicationStageRequest request, ISender sender, CancellationToken ct) =>
            (await sender.Send(new SetApplicationStageCommand(id, request.Stage, request.AssessmentNotes), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.RecruitmentWrite).WithName("SetHrApplicationStage");
        group.MapPost("/recruitment/interviews", async (ScheduleInterviewCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(id => $"/api/v1/hr/recruitment/interviews/{id}"))
            .RequirePermission(HrPermissions.RecruitmentWrite).WithName("ScheduleHrInterview");
        group.MapPut("/recruitment/interviews/{id:guid}/feedback", async (Guid id, RecordInterviewFeedbackRequest request, ISender sender, CancellationToken ct) =>
            (await sender.Send(new RecordInterviewFeedbackCommand(id, request.Feedback, request.Score), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.RecruitmentWrite).WithName("RecordHrInterviewFeedback");
        group.MapPost("/recruitment/offers", async (CreateJobOfferCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(id => $"/api/v1/hr/recruitment/offers/{id}"))
            .RequirePermission(HrPermissions.RecruitmentOffer).WithName("CreateHrJobOffer");
        group.MapGet("/recruitment/offers", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetJobOffersQuery(), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.RecruitmentRead).WithName("GetHrJobOffers");
        group.MapPost("/recruitment/offers/{id:guid}/decision", async (Guid id, DecideJobOfferRequest request, ISender sender, CancellationToken ct) =>
            (await sender.Send(new DecideJobOfferCommand(id, request.Accept), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.RecruitmentOffer).WithName("DecideHrJobOffer");
        group.MapPost("/recruitment/offers/{id:guid}/convert", async (Guid id, ConvertOfferRequest request, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ConvertOfferToEmployeeCommand(id, request.EmpCode, request.EmploymentType), ct)).ToCreatedHttpResult(x => $"/api/v1/hr/employees/{x.Id}"))
            .RequirePermission(HrPermissions.RecruitmentOffer).WithName("ConvertHrOfferToEmployee");
        group.MapGet("/onboarding/tasks", async (Guid? employeeId, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetOnboardingTasksQuery(employeeId), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.OnboardingManage).WithName("GetHrOnboardingTasks");
        group.MapPost("/onboarding/tasks/{id:guid}/complete", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new CompleteOnboardingTaskCommand(id), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.OnboardingManage).WithName("CompleteHrOnboardingTask");

        group.MapGet("/payroll/runs", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetPayrollRunsQuery(), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.PayrollRun);

        group.MapPost("/payroll/run", async (RunPayrollCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/hr/payroll/runs/{dto.Id}"))
            .RequirePermission(HrPermissions.PayrollRun);

        group.MapGet("/performance", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetPerformanceReviewsQuery(), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.EmployeesRead);
        group.MapPost("/performance", async (RecordPerformanceReviewCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/hr/performance/{dto.Id}"))
            .RequirePermission(HrPermissions.EmployeesWrite);

        group.MapGet("/training", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetTrainingEnrollmentsQuery(), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.EmployeesRead);
        group.MapPost("/training", async (EnrollTrainingCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/hr/training/{dto.Id}"))
            .RequirePermission(HrPermissions.EmployeesWrite);
        group.MapPost("/training/{id:guid}/complete", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new CompleteTrainingCommand(id), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.EmployeesWrite);

        group.MapGet("/benefits", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetBenefitEnrollmentsQuery(), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.EmployeesRead);
        group.MapPost("/benefits", async (EnrollBenefitCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/hr/benefits/{dto.Id}"))
            .RequirePermission(HrPermissions.EmployeesWrite);

        // Employee Self-Care (all self-service endpoints organized together)
        group.MapGet("/self-service/me", async (ERP.SharedKernel.Abstractions.ICurrentUser user, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetMySelfCarePortalQuery(user.UserId), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.SelfServiceAccess);
        group.MapPost("/self-service/me/leaves", async (SubmitMyLeaveRequest body, ERP.SharedKernel.Abstractions.ICurrentUser user, ISender sender, CancellationToken ct) =>
            (await sender.Send(new SubmitMyLeaveCommand(user.UserId, body.LeaveType, body.StartDate, body.EndDate), ct)).ToCreatedHttpResult(dto => $"/api/v1/hr/leaves/{dto.Id}"))
            .RequirePermission(HrPermissions.SelfServiceAccess);
        group.MapPost("/self-service/me/profile-requests", async (SubmitProfileUpdateRequest body, ERP.SharedKernel.Abstractions.ICurrentUser user, ISender sender, CancellationToken ct) =>
            (await sender.Send(new SubmitProfileUpdateRequestCommand(user.UserId, body.FieldName, body.RequestedValue, body.Reason), ct)).ToCreatedHttpResult(dto => $"/api/v1/hr/profile-requests/{dto.Id}"))
            .RequirePermission(HrPermissions.SelfServiceAccess);

        // HR Admin Review of Employee Profile Update Requests
        group.MapGet("/profile-requests", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetProfileUpdateRequestsQuery(), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.EmployeesRead);
        group.MapPost("/profile-requests/{id:guid}/review", async (Guid id, ReviewProfileUpdateRequest body, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ReviewProfileUpdateRequestCommand(id, body.Approve, body.ReviewNotes), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.EmployeesWrite);
    }
}

public sealed record DecideOvertimeRequest(bool Approve);
public sealed record SetApplicationStageRequest(ApplicationStage Stage, string AssessmentNotes);
public sealed record RecordInterviewFeedbackRequest(string Feedback, decimal Score);
public sealed record DecideJobOfferRequest(bool Accept);
public sealed record ConvertOfferRequest(string EmpCode, EmploymentType EmploymentType = EmploymentType.FullTime);

public sealed record RestructureOrganizationUnitRequest(Guid? ParentUnitId, string Name,
    ERP.Modules.HR.Domain.People.OrganizationUnitType Type, DateOnly EffectiveDate, DateOnly? EffectiveTo, string Reason);

public sealed record UpdateEmployeePersonalDetailsRequest(string FullName, string Email, string Phone, DateOnly? DateOfBirth, string Gender, string Address);
public sealed record LinkEmployeeIdentityRequest(string IdentityUserId);
public sealed record ChangeEmployeeAssignmentRequest(Guid OrganizationId, Guid OrganizationUnitId, Guid PositionId,
    ERP.Modules.HR.Domain.People.EmploymentType EmploymentType, ERP.Modules.HR.Domain.People.EmploymentChangeType ChangeType,
    DateOnly EffectiveDate, string Reason);
public sealed record ChangeEmployeeCompensationRequest(decimal MonthlySalary, string CurrencyCode, DateOnly EffectiveDate, string Reason);
public sealed record TerminateEmployeeRequest(DateOnly TerminationDate, string Reason);
public sealed record AddQualificationRequest(string QualificationType, string Institution, string Award, DateOnly? DateAwarded, DateOnly? ExpiresOn, string Reference);
public sealed record AddWorkExperienceRequest(string Employer, string JobTitle, DateOnly StartDate, DateOnly? EndDate, string Description);
public sealed record AddEmergencyContactRequest(string Name, string Relationship, string Phone, string Email);
public sealed record RegisterEmployeeDocumentRequest(string DocumentType, string FileName, string StorageKey, DateOnly? ExpiresOn);
public sealed record AddEmployeeContractRequest(string ContractNumber, string ContractType, DateOnly StartDate, DateOnly? EndDate, string DocumentStorageKey);
public sealed record AddDisciplinaryActionRequest(string ActionType, string Description, DateOnly DecisionDate, DateOnly? ReviewDate, string Outcome);
public sealed record SubmitMyLeaveRequest(string LeaveType, DateOnly StartDate, DateOnly EndDate);
public sealed record SubmitProfileUpdateRequest(string FieldName, string RequestedValue, string Reason);
public sealed record ReviewProfileUpdateRequest(bool Approve, string? ReviewNotes = null);
