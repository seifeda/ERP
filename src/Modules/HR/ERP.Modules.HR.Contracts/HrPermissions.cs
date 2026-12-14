namespace ERP.Modules.HR.Contracts;

public static class HrPermissions
{
    public const string EmployeesRead = "hr.employees.read";
    public const string EmployeesWrite = "hr.employees.write";
    public const string LeavesApprove = "hr.leaves.approve";
    public const string AttendanceRead = "hr.attendance.read";
    public const string AttendanceWrite = "hr.attendance.write";
    public const string AttendancePolicyWrite = "hr.attendance.policy.write";
    public const string AttendanceSelf = "hr.attendance.self";
    public const string SelfServiceAccess = "hr.self_service.access";
    public const string ShiftsWrite = "hr.shifts.write";
    public const string OvertimeApprove = "hr.overtime.approve";
    public const string FlexibleWorkApprove = "hr.flexible_work.approve";
    public const string ShiftSwapApprove = "hr.shift_swap.approve";
    public const string RecruitmentRead = "hr.recruitment.read";
    public const string RecruitmentWrite = "hr.recruitment.write";
    public const string RecruitmentApprove = "hr.recruitment.approve";
    public const string RecruitmentOffer = "hr.recruitment.offer";
    public const string OnboardingManage = "hr.onboarding.manage";
    public const string PayrollRun = "hr.payroll.run";
    public const string OrganizationRead = "hr.organization.read";
    public const string OrganizationWrite = "hr.organization.write";
    public const string EmployeeSensitiveRead = "hr.employees.sensitive.read";
    public const string EmployeeSensitiveWrite = "hr.employees.sensitive.write";
    public const string EmployeeEmploymentWrite = "hr.employees.employment.write";
    public const string EmployeeCompensationWrite = "hr.employees.compensation.write";
}
