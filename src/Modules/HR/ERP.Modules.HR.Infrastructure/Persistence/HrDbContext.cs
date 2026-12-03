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
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();
    public DbSet<PayrollRun> PayrollRuns => Set<PayrollRun>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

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
            b.Property(x => x.BaseMonthlySalary).HasPrecision(19, 4);
            b.HasIndex(x => new { x.TenantId, x.EmpCode }).IsUnique();
        });

        modelBuilder.Entity<LeaveRequest>(b =>
        {
            b.ToTable("leave_requests");
            b.HasKey(x => x.Id);
            b.Property(x => x.LeaveType).HasMaxLength(40).IsRequired();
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
    }
}
