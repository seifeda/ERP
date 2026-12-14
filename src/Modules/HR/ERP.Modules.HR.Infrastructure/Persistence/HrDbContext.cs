using ERP.BuildingBlocks.Persistence;
using ERP.Modules.HR.Application.Abstractions;
using ERP.Modules.HR.Domain.People;
using ERP.SharedKernel.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.HR.Infrastructure.Persistence;

public sealed class HrDbContext(
    DbContextOptions<HrDbContext> options,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ModuleDbContext(options, tenantContext, currentUser, clock), IHrDbContext
{
    protected override string Schema => "hr";

    public DbSet<Department> Departments => Set<Department>();
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<OrganizationUnit> OrganizationUnits => Set<OrganizationUnit>();
    public DbSet<OrganizationStructureChange> OrganizationStructureChanges => Set<OrganizationStructureChange>();
    public DbSet<JobGrade> JobGrades => Set<JobGrade>();
    public DbSet<Position> Positions => Set<Position>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<EmploymentHistory> EmploymentHistory => Set<EmploymentHistory>();
    public DbSet<CompensationHistory> CompensationHistory => Set<CompensationHistory>();
    public DbSet<EmployeeQualification> EmployeeQualifications => Set<EmployeeQualification>();
    public DbSet<EmployeeWorkExperience> EmployeeWorkExperiences => Set<EmployeeWorkExperience>();
    public DbSet<EmployeeEmergencyContact> EmployeeEmergencyContacts => Set<EmployeeEmergencyContact>();
    public DbSet<EmployeeDocument> EmployeeDocuments => Set<EmployeeDocument>();
    public DbSet<EmployeeContract> EmployeeContracts => Set<EmployeeContract>();
    public DbSet<EmployeeDisciplinaryAction> EmployeeDisciplinaryActions => Set<EmployeeDisciplinaryAction>();
    public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();
    public DbSet<LeaveBalance> LeaveBalances => Set<LeaveBalance>();
    public DbSet<AttendanceRecord> AttendanceRecords => Set<AttendanceRecord>();
    public DbSet<AttendancePolicy> AttendancePolicies => Set<AttendancePolicy>();
    public DbSet<ShiftPattern> ShiftPatterns => Set<ShiftPattern>();
    public DbSet<ShiftAssignment> ShiftAssignments => Set<ShiftAssignment>();
    public DbSet<ShiftSwapRequest> ShiftSwapRequests => Set<ShiftSwapRequest>();
    public DbSet<OvertimeRequest> OvertimeRequests => Set<OvertimeRequest>();
    public DbSet<FlexibleWorkArrangement> FlexibleWorkArrangements => Set<FlexibleWorkArrangement>();
    public DbSet<VacancyRequest> VacancyRequests => Set<VacancyRequest>();
    public DbSet<Vacancy> Vacancies => Set<Vacancy>();
    public DbSet<Candidate> Candidates => Set<Candidate>();
    public DbSet<JobApplication> JobApplications => Set<JobApplication>();
    public DbSet<CandidateInterview> CandidateInterviews => Set<CandidateInterview>();
    public DbSet<JobOffer> JobOffers => Set<JobOffer>();
    public DbSet<OnboardingTask> OnboardingTasks => Set<OnboardingTask>();
    public DbSet<PayrollRun> PayrollRuns => Set<PayrollRun>();
    public DbSet<PerformanceReview> PerformanceReviews => Set<PerformanceReview>();
    public DbSet<TrainingEnrollment> TrainingEnrollments => Set<TrainingEnrollment>();
    public DbSet<BenefitEnrollment> BenefitEnrollments => Set<BenefitEnrollment>();
    public DbSet<ProfileUpdateRequest> ProfileUpdateRequests => Set<ProfileUpdateRequest>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Organization>(b =>
        {
            b.ToTable("organizations"); b.HasKey(x => x.Id);
            b.Property(x => x.Code).HasMaxLength(32).IsRequired(); b.Property(x => x.Name).HasMaxLength(200).IsRequired();
            b.Property(x => x.CurrencyCode).HasMaxLength(3).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        });

        modelBuilder.Entity<OrganizationUnit>(b =>
        {
            b.ToTable("organization_units"); b.HasKey(x => x.Id);
            b.Property(x => x.Code).HasMaxLength(32).IsRequired(); b.Property(x => x.Name).HasMaxLength(150).IsRequired();
            b.Property(x => x.Type).HasConversion<string>().HasMaxLength(24);
            b.HasIndex(x => new { x.TenantId, x.OrganizationId, x.Code }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.OrganizationId, x.ParentUnitId });
        });

        modelBuilder.Entity<OrganizationStructureChange>(b =>
        {
            b.ToTable("organization_structure_changes"); b.HasKey(x => x.Id);
            b.Property(x => x.PreviousName).HasMaxLength(150).IsRequired(); b.Property(x => x.NewName).HasMaxLength(150).IsRequired();
            b.Property(x => x.Reason).HasMaxLength(500).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.OrganizationId, x.EffectiveDate });
        });

        modelBuilder.Entity<JobGrade>(b =>
        {
            b.ToTable("job_grades"); b.HasKey(x => x.Id);
            b.Property(x => x.Code).HasMaxLength(32).IsRequired(); b.Property(x => x.Name).HasMaxLength(120).IsRequired();
            b.Property(x => x.CurrencyCode).HasMaxLength(3).IsRequired();
            b.Property(x => x.MinimumSalary).HasPrecision(19, 4); b.Property(x => x.MaximumSalary).HasPrecision(19, 4);
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        });

        modelBuilder.Entity<Position>(b =>
        {
            b.ToTable("positions"); b.HasKey(x => x.Id);
            b.Property(x => x.Code).HasMaxLength(32).IsRequired(); b.Property(x => x.Title).HasMaxLength(150).IsRequired();
            b.Property(x => x.Requirements).HasMaxLength(4000).IsRequired(); b.Property(x => x.Responsibilities).HasMaxLength(4000).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.OrganizationId, x.Code }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId });
        });

        modelBuilder.Entity<Department>(b =>
        {
            b.ToTable("departments");
            b.HasKey(x => x.Id);
            b.Property(x => x.Code).HasMaxLength(32).IsRequired();
            b.Property(x => x.Name).HasMaxLength(150).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        });

        modelBuilder.Entity<Employee>(b =>
        {
            b.ToTable("employees");
            b.HasKey(x => x.Id);
            b.Property(x => x.EmpCode).HasMaxLength(32).IsRequired();
            b.Property(x => x.FullName).HasMaxLength(200).IsRequired();
            b.Property(x => x.Email).HasMaxLength(200).IsRequired();
            b.Property(x => x.IdentityUserId).HasMaxLength(200);
            b.Property(x => x.BaseMonthlySalary).HasPrecision(19, 4);
            b.Property(x => x.Phone).HasMaxLength(40).IsRequired();
            b.Property(x => x.Gender).HasMaxLength(40).IsRequired();
            b.Property(x => x.Address).HasMaxLength(500).IsRequired();
            b.Property(x => x.TerminationReason).HasMaxLength(500).IsRequired();
            b.Property(x => x.EmploymentType).HasConversion<string>().HasMaxLength(24);
            b.HasIndex(x => new { x.TenantId, x.EmpCode }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.IdentityUserId }).IsUnique().HasFilter("identity_user_id IS NOT NULL");
            b.HasIndex(x => new { x.TenantId, x.PositionId });
        });

        modelBuilder.Entity<EmploymentHistory>(b =>
        {
            b.ToTable("employee_employment_history"); b.HasKey(x => x.Id);
            b.Property(x => x.ChangeType).HasConversion<string>().HasMaxLength(24);
            b.Property(x => x.Reason).HasMaxLength(500).IsRequired(); b.Property(x => x.EmploymentType).HasMaxLength(24).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.EmployeeId, x.EffectiveDate });
        });

        modelBuilder.Entity<CompensationHistory>(b =>
        {
            b.ToTable("employee_compensation_history"); b.HasKey(x => x.Id);
            b.Property(x => x.MonthlySalary).HasPrecision(19, 4); b.Property(x => x.CurrencyCode).HasMaxLength(3).IsRequired();
            b.Property(x => x.Reason).HasMaxLength(500).IsRequired(); b.HasIndex(x => new { x.TenantId, x.EmployeeId, x.EffectiveDate });
        });

        modelBuilder.Entity<EmployeeQualification>(b =>
        {
            b.ToTable("employee_qualifications"); b.HasKey(x => x.Id);
            b.Property(x => x.QualificationType).HasMaxLength(50).IsRequired(); b.Property(x => x.Institution).HasMaxLength(200).IsRequired();
            b.Property(x => x.Award).HasMaxLength(200).IsRequired(); b.Property(x => x.Reference).HasMaxLength(100).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.EmployeeId });
        });

        modelBuilder.Entity<EmployeeWorkExperience>(b =>
        {
            b.ToTable("employee_work_experiences"); b.HasKey(x => x.Id);
            b.Property(x => x.Employer).HasMaxLength(200).IsRequired(); b.Property(x => x.JobTitle).HasMaxLength(150).IsRequired();
            b.Property(x => x.Description).HasMaxLength(2000).IsRequired(); b.HasIndex(x => new { x.TenantId, x.EmployeeId });
        });

        modelBuilder.Entity<EmployeeEmergencyContact>(b =>
        {
            b.ToTable("employee_emergency_contacts"); b.HasKey(x => x.Id);
            b.Property(x => x.Name).HasMaxLength(150).IsRequired(); b.Property(x => x.Relationship).HasMaxLength(80).IsRequired();
            b.Property(x => x.Phone).HasMaxLength(40).IsRequired(); b.Property(x => x.Email).HasMaxLength(200).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.EmployeeId });
        });

        modelBuilder.Entity<EmployeeDocument>(b =>
        {
            b.ToTable("employee_documents"); b.HasKey(x => x.Id);
            b.Property(x => x.DocumentType).HasMaxLength(50).IsRequired(); b.Property(x => x.FileName).HasMaxLength(260).IsRequired();
            b.Property(x => x.StorageKey).HasMaxLength(500).IsRequired(); b.HasIndex(x => new { x.TenantId, x.EmployeeId });
        });

        modelBuilder.Entity<EmployeeContract>(b =>
        {
            b.ToTable("employee_contracts"); b.HasKey(x => x.Id);
            b.Property(x => x.ContractNumber).HasMaxLength(80).IsRequired(); b.Property(x => x.ContractType).HasMaxLength(50).IsRequired();
            b.Property(x => x.DocumentStorageKey).HasMaxLength(500).IsRequired(); b.HasIndex(x => new { x.TenantId, x.ContractNumber }).IsUnique();
        });

        modelBuilder.Entity<EmployeeDisciplinaryAction>(b =>
        {
            b.ToTable("employee_disciplinary_actions"); b.HasKey(x => x.Id);
            b.Property(x => x.ActionType).HasMaxLength(80).IsRequired(); b.Property(x => x.Description).HasMaxLength(2000).IsRequired();
            b.Property(x => x.Outcome).HasMaxLength(1000).IsRequired(); b.HasIndex(x => new { x.TenantId, x.EmployeeId, x.DecisionDate });
        });

        modelBuilder.Entity<LeaveRequest>(b =>
        {
            b.ToTable("leave_requests");
            b.HasKey(x => x.Id);
            b.Property(x => x.LeaveType).HasMaxLength(40).IsRequired();
        });

        modelBuilder.Entity<LeaveBalance>(b =>
        {
            b.ToTable("leave_balances"); b.HasKey(x => x.Id); b.Property(x => x.LeaveType).HasMaxLength(40).IsRequired();
            b.Ignore(x => x.AvailableDays); b.Property(x => x.EntitledDays).HasPrecision(8, 2); b.Property(x => x.UsedDays).HasPrecision(8, 2); b.Property(x => x.CarriedDays).HasPrecision(8, 2);
            b.HasIndex(x => new { x.TenantId, x.EmployeeId, x.LeaveType, x.Year }).IsUnique();
        });
        modelBuilder.Entity<AttendanceRecord>(b =>
        {
            b.ToTable("attendance_records"); b.HasKey(x => x.Id); b.Property(x => x.Status).HasMaxLength(24).IsRequired();
            b.Property(x => x.Source).HasConversion<string>().HasMaxLength(16); b.Property(x => x.ExternalEventId).HasMaxLength(160);
            b.Ignore(x => x.WorkedHours); b.HasIndex(x => new { x.TenantId, x.EmployeeId, x.WorkDate }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.ExternalEventId }).IsUnique().HasFilter("external_event_id IS NOT NULL");
        });
        modelBuilder.Entity<AttendancePolicy>(b =>
        {
            b.ToTable("attendance_policies"); b.HasKey(x => x.Id); b.Property(x => x.TimeZoneId).HasMaxLength(80).IsRequired();
            b.HasIndex(x => x.TenantId).IsUnique();
        });
        modelBuilder.Entity<ShiftPattern>(b =>
        {
            b.ToTable("shift_patterns"); b.HasKey(x => x.Id); b.Property(x => x.Name).HasMaxLength(100).IsRequired(); b.Property(x => x.BreakMinutes).HasPrecision(8, 2);
            b.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
        });
        modelBuilder.Entity<ShiftAssignment>(b =>
        {
            b.ToTable("shift_assignments"); b.HasKey(x => x.Id); b.HasIndex(x => new { x.TenantId, x.EmployeeId, x.EffectiveFrom });
        });
        modelBuilder.Entity<ShiftSwapRequest>(b =>
        {
            b.ToTable("shift_swap_requests"); b.HasKey(x => x.Id); b.Property(x => x.Reason).HasMaxLength(1000).IsRequired();
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(16); b.HasIndex(x => new { x.TenantId, x.RequestingEmployeeId, x.WorkDate });
        });
        modelBuilder.Entity<OvertimeRequest>(b =>
        {
            b.ToTable("overtime_requests"); b.HasKey(x => x.Id); b.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            b.Property(x => x.Hours).HasPrecision(8, 2); b.Property(x => x.RateMultiplier).HasPrecision(5, 2); b.Property(x => x.Reason).HasMaxLength(1000).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.EmployeeId, x.WorkDate });
        });
        modelBuilder.Entity<FlexibleWorkArrangement>(b =>
        {
            b.ToTable("flexible_work_arrangements"); b.HasKey(x => x.Id); b.Property(x => x.Type).HasConversion<string>().HasMaxLength(24); b.Property(x => x.Notes).HasMaxLength(1000).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.EmployeeId, x.StartDate });
        });
        modelBuilder.Entity<VacancyRequest>(b =>
        {
            b.ToTable("vacancy_requests"); b.HasKey(x => x.Id); b.Property(x => x.BusinessReason).HasMaxLength(2000).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.Id }).IsUnique(); b.HasIndex(x => new { x.TenantId, x.PositionId, x.Status });
        });
        modelBuilder.Entity<Vacancy>(b =>
        {
            b.ToTable("vacancies"); b.HasKey(x => x.Id); b.Property(x => x.Code).HasMaxLength(40).IsRequired(); b.Property(x => x.Title).HasMaxLength(150).IsRequired(); b.Property(x => x.Description).HasMaxLength(4000).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique(); b.HasIndex(x => new { x.TenantId, x.VacancyRequestId }).IsUnique(); b.HasIndex(x => new { x.TenantId, x.Id }).IsUnique();
        });
        modelBuilder.Entity<Candidate>(b =>
        {
            b.ToTable("candidates"); b.HasKey(x => x.Id); b.Property(x => x.FullName).HasMaxLength(200).IsRequired(); b.Property(x => x.Email).HasMaxLength(254).IsRequired();
            b.Property(x => x.Phone).HasMaxLength(40).IsRequired(); b.Property(x => x.ProfileReference).HasMaxLength(500).IsRequired(); b.HasIndex(x => new { x.TenantId, x.Email }).IsUnique();
        });
        modelBuilder.Entity<JobApplication>(b =>
        {
            b.ToTable("job_applications"); b.HasKey(x => x.Id); b.Property(x => x.AssessmentNotes).HasMaxLength(2000).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.VacancyId, x.CandidateId }).IsUnique(); b.HasIndex(x => new { x.TenantId, x.VacancyId, x.Stage }); b.HasIndex(x => new { x.TenantId, x.Id }).IsUnique();
        });
        modelBuilder.Entity<CandidateInterview>(b =>
        {
            b.ToTable("candidate_interviews"); b.HasKey(x => x.Id); b.Property(x => x.Interviewer).HasMaxLength(200).IsRequired(); b.Property(x => x.LocationOrLink).HasMaxLength(500).IsRequired(); b.Property(x => x.Feedback).HasMaxLength(2000).IsRequired(); b.Property(x => x.Score).HasPrecision(5, 2);
            b.HasIndex(x => new { x.TenantId, x.ApplicationId, x.ScheduledAt });
        });
        modelBuilder.Entity<JobOffer>(b =>
        {
            b.ToTable("job_offers"); b.HasKey(x => x.Id); b.Property(x => x.MonthlySalary).HasPrecision(19, 4); b.Property(x => x.CurrencyCode).HasMaxLength(3).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.ApplicationId }).IsUnique(); b.HasIndex(x => new { x.TenantId, x.Id }).IsUnique();
        });
        modelBuilder.Entity<OnboardingTask>(b =>
        {
            b.ToTable("onboarding_tasks"); b.HasKey(x => x.Id); b.Property(x => x.Title).HasMaxLength(160).IsRequired(); b.Property(x => x.OwnerRole).HasMaxLength(80).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.EmployeeId, x.Status, x.DueDate });
        });

        modelBuilder.Entity<PayrollRun>(b =>
        {
            b.ToTable("payroll_runs");
            b.HasKey(x => x.Id);
            b.Property(x => x.RunNumber).HasMaxLength(40).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.RunNumber }).IsUnique();
            b.HasMany(x => x.Payslips).WithOne().HasForeignKey(p => p.PayrollRunId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(x => x.Payslips).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<Payslip>(b =>
        {
            b.ToTable("payslips");
            b.HasKey(x => x.Id);
            b.Property(x => x.EmployeeName).HasMaxLength(200).IsRequired();
            b.Property(x => x.GrossPay).HasPrecision(19, 4);
            b.Property(x => x.Deductions).HasPrecision(19, 4);
            b.Property(x => x.NetPay).HasPrecision(19, 4);
        });

        modelBuilder.Entity<PerformanceReview>(b =>
        {
            b.ToTable("performance_reviews"); b.HasKey(x => x.Id);
            b.Property(x => x.ReviewPeriod).HasMaxLength(32).IsRequired();
            b.Property(x => x.ReviewerName).HasMaxLength(150).IsRequired();
            b.Property(x => x.Rating).HasPrecision(4, 2);
            b.Property(x => x.GoalsSummary).HasMaxLength(500).IsRequired();
            b.Property(x => x.Feedback).HasMaxLength(1000);
        });

        modelBuilder.Entity<TrainingEnrollment>(b =>
        {
            b.ToTable("training_enrollments"); b.HasKey(x => x.Id);
            b.Property(x => x.CourseName).HasMaxLength(200).IsRequired();
            b.Property(x => x.Provider).HasMaxLength(150).IsRequired();
        });

        modelBuilder.Entity<BenefitEnrollment>(b =>
        {
            b.ToTable("benefit_enrollments"); b.HasKey(x => x.Id);
            b.Property(x => x.PlanName).HasMaxLength(150).IsRequired();
            b.Property(x => x.EmployerContribution).HasPrecision(19, 4);
            b.Property(x => x.EmployeeContribution).HasPrecision(19, 4);
        });

        modelBuilder.Entity<ProfileUpdateRequest>(b =>
        {
            b.ToTable("profile_update_requests"); b.HasKey(x => x.Id);
            b.Property(x => x.FieldName).HasMaxLength(64).IsRequired();
            b.Property(x => x.CurrentValue).HasMaxLength(300).IsRequired();
            b.Property(x => x.RequestedValue).HasMaxLength(300).IsRequired();
            b.Property(x => x.Reason).HasMaxLength(500).IsRequired();
            b.Property(x => x.ReviewedBy).HasMaxLength(128);
            b.Property(x => x.ReviewNotes).HasMaxLength(500);
            b.HasIndex(x => new { x.TenantId, x.EmployeeId, x.Status });
        });
    }
}
