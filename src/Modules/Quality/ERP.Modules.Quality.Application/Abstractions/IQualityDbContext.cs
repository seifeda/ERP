using ERP.Modules.Quality.Domain.Inspections;
using ERP.SharedKernel.Messaging;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Quality.Application.Abstractions;

public interface IQualityDbContext
{
    DbSet<QualityInspection> Inspections { get; }
    DbSet<NonConformanceReport> Ncrs { get; }
    DbSet<InspectionPlan> InspectionPlans { get; }
    DbSet<CalibrationRecord> CalibrationRecords { get; }

    void StageIntegrationEvent(IIntegrationEvent integrationEvent);
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
