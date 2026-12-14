using ERP.BuildingBlocks.Web;
using ERP.Modules.Quality.Application.Inspections;
using ERP.Modules.Quality.Contracts;
using ERP.SharedKernel.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ERP.Modules.Quality.Infrastructure.Endpoints;

public static class QualityEndpoints
{
    public static void MapQualityEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/quality").WithTags("Quality");

        group.MapGet("/inspections", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetInspectionsQuery(), ct)).ToHttpResult())
            .RequirePermission(QualityPermissions.InspectionsRead);

        group.MapPost("/inspections", async (RecordInspectionCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/quality/inspections/{dto.Id}"))
            .RequirePermission(QualityPermissions.InspectionsWrite);

        group.MapGet("/ncr", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetNcrsQuery(), ct)).ToHttpResult())
            .RequirePermission(QualityPermissions.InspectionsRead);

        group.MapPost("/ncr/{id:guid}/close", async (Guid id, CloseNcrRequest body, ISender sender, CancellationToken ct) =>
            (await sender.Send(new CloseNcrCommand(id, body.RootCause, body.CorrectiveAction), ct)).ToHttpResult())
            .RequirePermission(QualityPermissions.NcrWrite);

        group.MapGet("/plans", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetInspectionPlansQuery(), ct)).ToHttpResult())
            .RequirePermission(QualityPermissions.InspectionsRead);

        group.MapPost("/plans", async (CreateInspectionPlanCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/quality/plans/{dto.Id}"))
            .RequirePermission(QualityPermissions.InspectionsWrite);

        group.MapGet("/calibrations", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetCalibrationRecordsQuery(), ct)).ToHttpResult())
            .RequirePermission(QualityPermissions.InspectionsRead);

        group.MapPost("/calibrations", async (RecordCalibrationCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedHttpResult(dto => $"/api/v1/quality/calibrations/{dto.Id}"))
            .RequirePermission(QualityPermissions.InspectionsWrite);
    }
}

public sealed record CloseNcrRequest(string RootCause, string CorrectiveAction);
