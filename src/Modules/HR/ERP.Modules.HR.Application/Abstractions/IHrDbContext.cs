using ERP.Modules.HR.Domain.People;
using ERP.SharedKernel.Messaging;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.HR.Application.Abstractions;

public interface IHrDbContext
{
    DbSet<Department> Departments { get; }
    DbSet<ERP.Modules.HR.Domain.People.Organization> Organizations { get; }
    DbSet<OrganizationUnit> OrganizationUnits { get; }
    DbSet<OrganizationStructureChange> OrganizationStructureChanges { get; }
    DbSet<JobGrade> JobGrades { get; }
    DbSet<Position> Positions { get; }
    DbSet<Employee> Employees { get; }
    DbSet<EmploymentHistory> EmploymentHistory { get; }
    DbSet<CompensationHistory> CompensationHistory { get; }
    DbSet<EmployeeQualification> EmployeeQualifications { get; }
    DbSet<EmployeeWorkExperience> EmployeeWorkExperiences { get; }
    DbSet<EmployeeEmergencyContact> EmployeeEmergencyContacts { get; }
    DbSet<EmployeeDocument> EmployeeDocuments { get; }
    DbSet<EmployeeContract> EmployeeContracts { get; }
    DbSet<EmployeeDisciplinaryAction> EmployeeDisciplinaryActions { get; }
    DbSet<LeaveRequest> LeaveRequests { get; }
    DbSet<LeaveBalance> LeaveBalances { get; }
    DbSet<AttendanceRecord> AttendanceRecords { get; }
    DbSet<AttendancePolicy> AttendancePolicies { get; }
    DbSet<ShiftPattern> ShiftPatterns { get; }
    DbSet<ShiftAssignment> ShiftAssignments { get; }
    DbSet<ShiftSwapRequest> ShiftSwapRequests { get; }
    DbSet<OvertimeRequest> OvertimeRequests { get; }
    DbSet<FlexibleWorkArrangement> FlexibleWorkArrangements { get; }
    DbSet<VacancyRequest> VacancyRequests { get; }
    DbSet<Vacancy> Vacancies { get; }
    DbSet<Candidate> Candidates { get; }
    DbSet<JobApplication> JobApplications { get; }
    DbSet<CandidateInterview> CandidateInterviews { get; }
    DbSet<JobOffer> JobOffers { get; }
    DbSet<OnboardingTask> OnboardingTasks { get; }
    DbSet<PayrollRun> PayrollRuns { get; }
    DbSet<PerformanceReview> PerformanceReviews { get; }
    DbSet<TrainingEnrollment> TrainingEnrollments { get; }
    DbSet<BenefitEnrollment> BenefitEnrollments { get; }
    DbSet<ProfileUpdateRequest> ProfileUpdateRequests { get; }

    void StageIntegrationEvent(IIntegrationEvent integrationEvent);
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
