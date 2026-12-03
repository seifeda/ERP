using ERP.BuildingBlocks;
using ERP.BuildingBlocks.Modules;
using ERP.Modules.HR.Application.Abstractions;
using ERP.Modules.HR.Application.People;
using ERP.Modules.HR.Contracts;
using ERP.Modules.HR.Infrastructure.Endpoints;
using ERP.Modules.HR.Infrastructure.Persistence;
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
            new("Employees", "/hr/employees", HrPermissions.EmployeesRead),
            new("Leave requests", "/hr/leaves", HrPermissions.EmployeesRead),
            new("Payroll runs", "/hr/payroll", HrPermissions.PayrollRun)
        ]);

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<HrDbContext>(configuration, "hr");
        services.AddScoped<IHrDbContext>(sp => sp.GetRequiredService<HrDbContext>());

        services.AddValidatorsFromAssemblyContaining<OnboardEmployeeValidator>();

        services.AddScoped<IRequestHandler<OnboardEmployeeCommand, Result<EmployeeDto>>, OnboardEmployeeHandler>();
        services.AddScoped<IRequestHandler<GetEmployeesQuery, Result<IReadOnlyList<EmployeeDto>>>, GetEmployeesHandler>();
        services.AddScoped<IRequestHandler<SubmitLeaveCommand, Result<LeaveRequestDto>>, SubmitLeaveHandler>();
        services.AddScoped<IRequestHandler<ApproveLeaveCommand, Result>, ApproveLeaveHandler>();
        services.AddScoped<IRequestHandler<GetLeavesQuery, Result<IReadOnlyList<LeaveRequestDto>>>, GetLeavesHandler>();
        services.AddScoped<IRequestHandler<RunPayrollCommand, Result<PayrollRunDto>>, RunPayrollHandler>();
        services.AddScoped<IRequestHandler<GetPayrollRunsQuery, Result<IReadOnlyList<PayrollRunDto>>>, GetPayrollRunsHandler>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) =>
        endpoints.MapHrEndpoints();
}
