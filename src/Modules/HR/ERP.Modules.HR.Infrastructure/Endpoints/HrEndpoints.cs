using ERP.BuildingBlocks.Web;
using ERP.Modules.HR.Application.People;
using ERP.Modules.HR.Contracts;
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

        group.MapGet("/employees", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetEmployeesQuery(), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.EmployeesRead);

        group.MapPost("/employees", async (OnboardEmployeeCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/hr/employees/{dto.Id}"))
            .RequirePermission(HrPermissions.EmployeesWrite);

        group.MapGet("/leaves", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetLeavesQuery(), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.EmployeesRead);

        group.MapPost("/leaves", async (SubmitLeaveCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/hr/leaves/{dto.Id}"))
            .RequirePermission(HrPermissions.EmployeesRead);

        group.MapPost("/leaves/{id:guid}/approve", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ApproveLeaveCommand(id), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.LeavesApprove);

        group.MapGet("/payroll/runs", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetPayrollRunsQuery(), ct)).ToHttpResult())
            .RequirePermission(HrPermissions.PayrollRun);

        group.MapPost("/payroll/run", async (RunPayrollCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/hr/payroll/runs/{dto.Id}"))
            .RequirePermission(HrPermissions.PayrollRun);
    }
}
