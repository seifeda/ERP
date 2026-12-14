using ERP.BuildingBlocks;
using ERP.BuildingBlocks.Modules;
using ERP.Modules.Quality.Application.Abstractions;
using ERP.Modules.Quality.Application.Inspections;
using ERP.Modules.Quality.Contracts;
using ERP.Modules.Quality.Infrastructure.Endpoints;
using ERP.Modules.Quality.Infrastructure.Persistence;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Modules;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.Modules.Quality.Infrastructure;

public sealed class QualityModule : IModule
{
    public ModuleDescriptor Descriptor { get; } = new(
        Name: "Quality",
        Schema: "quality",
        BasePath: "/quality",
        Icon: "check",
        Order: 60,
        Navigation:
        [
            new("Inspections", "/quality/inspections", QualityPermissions.InspectionsRead),
            new("NCR & CAPA", "/quality/ncrs", QualityPermissions.InspectionsRead),
            new("Plans & calibration", "/quality/controls", QualityPermissions.InspectionsRead)
        ]);

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<QualityDbContext>(configuration, "quality");
        services.AddScoped<IQualityDbContext>(sp => sp.GetRequiredService<QualityDbContext>());

        services.AddValidatorsFromAssemblyContaining<RecordInspectionValidator>();

        services.AddScoped<IRequestHandler<RecordInspectionCommand, Result<InspectionDto>>, RecordInspectionHandler>();
        services.AddScoped<IRequestHandler<CloseNcrCommand, Result>, CloseNcrHandler>();
        services.AddScoped<IRequestHandler<GetInspectionsQuery, Result<IReadOnlyList<InspectionDto>>>, GetInspectionsHandler>();
        services.AddScoped<IRequestHandler<GetNcrsQuery, Result<IReadOnlyList<NcrDto>>>, GetNcrsHandler>();
        services.AddScoped<IRequestHandler<CreateInspectionPlanCommand, Result<InspectionPlanDto>>, CreateInspectionPlanHandler>();
        services.AddScoped<IRequestHandler<GetInspectionPlansQuery, Result<IReadOnlyList<InspectionPlanDto>>>, GetInspectionPlansHandler>();
        services.AddScoped<IRequestHandler<RecordCalibrationCommand, Result<CalibrationRecordDto>>, RecordCalibrationHandler>();
        services.AddScoped<IRequestHandler<GetCalibrationRecordsQuery, Result<IReadOnlyList<CalibrationRecordDto>>>, GetCalibrationRecordsHandler>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) =>
        endpoints.MapQualityEndpoints();
}
