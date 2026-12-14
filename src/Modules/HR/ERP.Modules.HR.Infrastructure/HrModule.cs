using ERP.BuildingBlocks;
using ERP.BuildingBlocks.Modules;
using ERP.Modules.HR.Application.Abstractions;
using ERP.Modules.HR.Application.People;
using ERP.Modules.HR.Application.Organization;
using ERP.Modules.HR.Contracts;
using ERP.Modules.HR.Infrastructure.Endpoints;
using ERP.Modules.HR.Infrastructure.Persistence;
using ERP.Modules.HR.Infrastructure.Services;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Modules;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.Modules.HR.Infrastructure;

public sealed class HrModule : IModule
{
    public ModuleDescriptor Descriptor { get; } = new(
        Name: "HR & Payroll",
        Schema: "hr",
        BasePath: "/hr",
        Icon: "layers",
        Order: 80,
        Navigation:
        [
            new("Employees", "/hr/employees", HrPermissions.EmployeeSensitiveRead),
            new("Organization structure", "/hr/organization", HrPermissions.OrganizationRead),
            new("Leave requests", "/hr/leaves", HrPermissions.EmployeesRead),
            new("Attendance & shifts", "/hr/attendance", HrPermissions.AttendancePolicyWrite),
            new("Employee Self-Care", "/self-service", HrPermissions.SelfServiceAccess),
            new("Recruitment", "/hr/recruitment", HrPermissions.RecruitmentRead),
            new("Talent & benefits", "/hr/talent", HrPermissions.EmployeesRead),
            new("Payroll runs", "/hr/payroll", HrPermissions.PayrollRun)
        ]);

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<HrDbContext>(configuration, "hr");
        services.AddScoped<IHrDbContext>(sp => sp.GetRequiredService<HrDbContext>());
        services.AddScoped<IOrganizationDirectory, OrganizationDirectory>();

        services.AddValidatorsFromAssemblyContaining<OnboardEmployeeValidator>();

        services.AddScoped<IRequestHandler<OnboardEmployeeCommand, Result<EmployeeDto>>, OnboardEmployeeHandler>();
        services.AddScoped<IRequestHandler<GetEmployeesQuery, Result<IReadOnlyList<EmployeeDto>>>, GetEmployeesHandler>();
        services.AddScoped<IRequestHandler<SubmitLeaveCommand, Result<LeaveRequestDto>>, SubmitLeaveHandler>();
        services.AddScoped<IRequestHandler<ApproveLeaveCommand, Result>, ApproveLeaveHandler>();
        services.AddScoped<IRequestHandler<RejectLeaveCommand, Result>, RejectLeaveHandler>();
        services.AddScoped<IRequestHandler<GetLeavesQuery, Result<IReadOnlyList<LeaveRequestDto>>>, GetLeavesHandler>();
        services.AddScoped<IRequestHandler<ClockInCommand, Result<AttendanceDto>>, ClockInHandler>();
        services.AddScoped<IRequestHandler<ClockOutCommand, Result<AttendanceDto>>, ClockOutHandler>();
        services.AddScoped<IRequestHandler<GetAttendanceQuery, Result<IReadOnlyList<AttendanceDto>>>, GetAttendanceHandler>();
        services.AddScoped<IRequestHandler<ConfigureAttendancePolicyCommand, Result<AttendancePolicyDto>>, ConfigureAttendancePolicyHandler>();
        services.AddScoped<IRequestHandler<GetAttendancePolicyQuery, Result<AttendancePolicyDto?>>, GetAttendancePolicyHandler>();
        services.AddScoped<IRequestHandler<GetShiftPatternsQuery, Result<IReadOnlyList<ShiftPatternDto>>>, GetShiftPatternsHandler>();
        services.AddScoped<IRequestHandler<GetShiftAssignmentsQuery, Result<IReadOnlyList<ShiftAssignmentDto>>>, GetShiftAssignmentsHandler>();
        services.AddScoped<IRequestHandler<GetMyAttendanceStatusQuery, Result<MyAttendanceStatusDto>>, GetMyAttendanceStatusHandler>();
        services.AddScoped<IRequestHandler<ClockInForMeCommand, Result<AttendanceDto>>, ClockInForMeHandler>();
        services.AddScoped<IRequestHandler<ClockOutForMeCommand, Result<AttendanceDto>>, ClockOutForMeHandler>();
        services.AddScoped<IRequestHandler<ConfigureLeaveBalanceCommand, Result<LeaveBalanceDto>>, ConfigureLeaveBalanceHandler>();
        services.AddScoped<IRequestHandler<GetLeaveBalancesQuery, Result<IReadOnlyList<LeaveBalanceDto>>>, GetLeaveBalancesHandler>();
        services.AddScoped<IRequestHandler<CreateShiftPatternCommand, Result<Guid>>, CreateShiftPatternHandler>();
        services.AddScoped<IRequestHandler<AssignShiftCommand, Result<Guid>>, AssignShiftHandler>();
        services.AddScoped<IRequestHandler<RequestShiftSwapCommand, Result<Guid>>, RequestShiftSwapHandler>();
        services.AddScoped<IRequestHandler<DecideShiftSwapCommand, Result>, DecideShiftSwapHandler>();
        services.AddScoped<IRequestHandler<SubmitOvertimeCommand, Result<Guid>>, SubmitOvertimeHandler>();
        services.AddScoped<IRequestHandler<DecideOvertimeCommand, Result>, DecideOvertimeHandler>();
        services.AddScoped<IRequestHandler<RequestFlexibleWorkCommand, Result<Guid>>, RequestFlexibleWorkHandler>();
        services.AddScoped<IRequestHandler<DecideFlexibleWorkCommand, Result>, DecideFlexibleWorkHandler>();
        services.AddScoped<IRequestHandler<GetAbsenceTrendQuery, Result<AbsenceTrendDto>>, GetAbsenceTrendHandler>();
        services.AddScoped<IRequestHandler<SubmitVacancyRequestCommand, Result<Guid>>, SubmitVacancyRequestHandler>();
        services.AddScoped<IRequestHandler<DecideVacancyRequestCommand, Result>, DecideVacancyRequestHandler>();
        services.AddScoped<IRequestHandler<GetVacancyRequestsQuery, Result<IReadOnlyList<VacancyRequestDto>>>, GetVacancyRequestsHandler>();
        services.AddScoped<IRequestHandler<CreateVacancyCommand, Result<VacancyDto>>, CreateVacancyHandler>();
        services.AddScoped<IRequestHandler<PublishVacancyCommand, Result>, PublishVacancyHandler>();
        services.AddScoped<IRequestHandler<GetVacanciesQuery, Result<IReadOnlyList<VacancyDto>>>, GetVacanciesHandler>();
        services.AddScoped<IRequestHandler<ApplyToVacancyCommand, Result<Guid>>, ApplyToVacancyHandler>();
        services.AddScoped<IRequestHandler<SetApplicationStageCommand, Result>, SetApplicationStageHandler>();
        services.AddScoped<IRequestHandler<GetApplicationsQuery, Result<IReadOnlyList<RecruitmentApplicationDto>>>, GetApplicationsHandler>();
        services.AddScoped<IRequestHandler<ScheduleInterviewCommand, Result<Guid>>, ScheduleInterviewHandler>();
        services.AddScoped<IRequestHandler<RecordInterviewFeedbackCommand, Result>, RecordInterviewFeedbackHandler>();
        services.AddScoped<IRequestHandler<CreateJobOfferCommand, Result<Guid>>, CreateJobOfferHandler>();
        services.AddScoped<IRequestHandler<GetJobOffersQuery, Result<IReadOnlyList<JobOfferDto>>>, GetJobOffersHandler>();
        services.AddScoped<IRequestHandler<DecideJobOfferCommand, Result>, DecideJobOfferHandler>();
        services.AddScoped<IRequestHandler<ConvertOfferToEmployeeCommand, Result<EmployeeDto>>, ConvertOfferToEmployeeHandler>();
        services.AddScoped<IRequestHandler<GetOnboardingTasksQuery, Result<IReadOnlyList<OnboardingTaskDto>>>, GetOnboardingTasksHandler>();
        services.AddScoped<IRequestHandler<CompleteOnboardingTaskCommand, Result>, CompleteOnboardingTaskHandler>();
        services.AddScoped<IRequestHandler<RunPayrollCommand, Result<PayrollRunDto>>, RunPayrollHandler>();
        services.AddScoped<IRequestHandler<GetPayrollRunsQuery, Result<IReadOnlyList<PayrollRunDto>>>, GetPayrollRunsHandler>();
        services.AddValidatorsFromAssemblyContaining<CreateOrganizationUnitValidator>();
        services.AddScoped<IRequestHandler<GetOrganizationStructureQuery, Result<OrganizationStructureDto>>, GetOrganizationStructureHandler>();
        services.AddScoped<IRequestHandler<CreateOrganizationCommand, Result<OrganizationDto>>, CreateOrganizationHandler>();
        services.AddScoped<IRequestHandler<CreateOrganizationUnitCommand, Result<OrganizationUnitDto>>, CreateOrganizationUnitHandler>();
        services.AddScoped<IRequestHandler<RestructureOrganizationUnitCommand, Result<OrganizationUnitDto>>, RestructureOrganizationUnitHandler>();
        services.AddScoped<IRequestHandler<CreateJobGradeCommand, Result<JobGradeDto>>, CreateJobGradeHandler>();
        services.AddScoped<IRequestHandler<CreatePositionCommand, Result<PositionDto>>, CreatePositionHandler>();
        services.AddScoped<IRequestHandler<GetEmployeeProfileQuery, Result<EmployeeProfileDto>>, GetEmployeeProfileHandler>();
        services.AddScoped<IRequestHandler<UpdateEmployeePersonalDetailsCommand, Result>, UpdateEmployeePersonalDetailsHandler>();
        services.AddScoped<IRequestHandler<ChangeEmployeeAssignmentCommand, Result>, ChangeEmployeeAssignmentHandler>();
        services.AddScoped<IRequestHandler<ChangeEmployeeCompensationCommand, Result>, ChangeEmployeeCompensationHandler>();
        services.AddScoped<IRequestHandler<TerminateEmployeeCommand, Result>, TerminateEmployeeHandler>();
        services.AddScoped<IRequestHandler<LinkEmployeeIdentityCommand, Result>, LinkEmployeeIdentityHandler>();
        services.AddScoped<IRequestHandler<AddQualificationCommand, Result>, AddQualificationHandler>();
        services.AddScoped<IRequestHandler<AddWorkExperienceCommand, Result>, AddWorkExperienceHandler>();
        services.AddScoped<IRequestHandler<AddEmergencyContactCommand, Result>, AddEmergencyContactHandler>();
        services.AddScoped<IRequestHandler<RegisterEmployeeDocumentCommand, Result>, RegisterEmployeeDocumentHandler>();
        services.AddScoped<IRequestHandler<AddEmployeeContractCommand, Result>, AddEmployeeContractHandler>();
        services.AddScoped<IRequestHandler<AddDisciplinaryActionCommand, Result>, AddDisciplinaryActionHandler>();
        services.AddScoped<IRequestHandler<RecordPerformanceReviewCommand, Result<PerformanceReviewDto>>, RecordPerformanceReviewHandler>();
        services.AddScoped<IRequestHandler<GetPerformanceReviewsQuery, Result<IReadOnlyList<PerformanceReviewDto>>>, GetPerformanceReviewsHandler>();
        services.AddScoped<IRequestHandler<EnrollTrainingCommand, Result<TrainingEnrollmentDto>>, EnrollTrainingHandler>();
        services.AddScoped<IRequestHandler<CompleteTrainingCommand, Result>, CompleteTrainingHandler>();
        services.AddScoped<IRequestHandler<GetTrainingEnrollmentsQuery, Result<IReadOnlyList<TrainingEnrollmentDto>>>, GetTrainingEnrollmentsHandler>();
        services.AddScoped<IRequestHandler<EnrollBenefitCommand, Result<BenefitEnrollmentDto>>, EnrollBenefitHandler>();
        services.AddScoped<IRequestHandler<GetBenefitEnrollmentsQuery, Result<IReadOnlyList<BenefitEnrollmentDto>>>, GetBenefitEnrollmentsHandler>();
        services.AddScoped<IRequestHandler<GetMySelfCarePortalQuery, Result<SelfCarePortalDto>>, GetMySelfCarePortalHandler>();
        services.AddScoped<IRequestHandler<SubmitMyLeaveCommand, Result<LeaveRequestDto>>, SubmitMyLeaveHandler>();
        services.AddScoped<IRequestHandler<SubmitProfileUpdateRequestCommand, Result<ProfileUpdateRequestDto>>, SubmitProfileUpdateRequestHandler>();
        services.AddScoped<IRequestHandler<GetProfileUpdateRequestsQuery, Result<IReadOnlyList<ProfileUpdateRequestDto>>>, GetProfileUpdateRequestsHandler>();
        services.AddScoped<IRequestHandler<ReviewProfileUpdateRequestCommand, Result>, ReviewProfileUpdateRequestHandler>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) =>
        endpoints.MapHrEndpoints();
}
