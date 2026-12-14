using ERP.Modules.Inventory.Contracts;
using ERP.Modules.Quality.Application.Abstractions;
using ERP.Modules.Quality.Contracts.Events;
using ERP.Modules.Quality.Domain.Inspections;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Quality.Application.Inspections;

public sealed record InspectionDto(Guid Id, string InspectionNumber, Guid StockItemId, string ItemLabel, InspectionStage Stage, string ReferenceNumber, InspectionResult Result, string? Notes, DateTimeOffset InspectedAt);
public sealed record NcrDto(Guid Id, string NcrNumber, Guid InspectionId, string DefectCode, string Severity, string? RootCause, string? CorrectiveAction, NcrStatus Status, DateTimeOffset? ClosedAt);

public sealed record RecordInspectionCommand(
    Guid StockItemId,
    string ItemLabel,
    InspectionStage Stage,
    string ReferenceNumber,
    InspectionResult Result,
    string? Notes = null,
    string? DefectCode = null,
    Guid? WarehouseId = null,
    decimal QuarantineQuantity = 0m) : ICommand<InspectionDto>;

public sealed class RecordInspectionValidator : AbstractValidator<RecordInspectionCommand>
{
    public RecordInspectionValidator()
    {
        RuleFor(x => x.StockItemId).NotEmpty();
        RuleFor(x => x.ReferenceNumber).NotEmpty().MaximumLength(100);
    }
}

public sealed class RecordInspectionHandler(
    IQualityDbContext db,
    IInventoryStockContract inventory,
    ITenantContext tenantContext,
    IDateTimeProvider clock) : IRequestHandler<RecordInspectionCommand, Result<InspectionDto>>
{
    public async Task<Result<InspectionDto>> Handle(RecordInspectionCommand request, CancellationToken ct)
    {
        var count = await db.Inspections.CountAsync(ct);
        var number = $"QC-{clock.TodayUtc:yyyyMM}-{count + 1:D4}";

        var created = QualityInspection.Record(
            tenantContext.TenantId, number, request.StockItemId, request.ItemLabel,
            request.Stage, request.ReferenceNumber, request.Result, clock.UtcNow, request.Notes);

        if (created.IsFailure) return created.Error;

        var ins = created.Value;
        db.Inspections.Add(ins);

        if (ins.Result == InspectionResult.Failed)
        {
            var ncrCount = await db.Ncrs.CountAsync(ct);
            var ncrRes = NonConformanceReport.Open(
                tenantContext.TenantId,
                $"NCR-{clock.TodayUtc:yyyyMM}-{ncrCount + 1:D4}",
                ins.Id,
                string.IsNullOrWhiteSpace(request.DefectCode) ? "DEF-001" : request.DefectCode,
                "Major");

            if (ncrRes.IsSuccess)
            {
                db.Ncrs.Add(ncrRes.Value);
            }

            db.StageIntegrationEvent(new InspectionFailed(
                tenantContext.TenantId, ins.Id, ins.StockItemId, ins.ReferenceNumber, ins.Notes ?? "Inspection failed"));

            if (request.WarehouseId.HasValue && request.QuarantineQuantity > 0m)
            {
                var qRes = await inventory.QuarantineStockAsync(ins.StockItemId, request.WarehouseId.Value, request.QuarantineQuantity, ins.InspectionNumber, ct);
                if (qRes.IsFailure) return qRes.Error;
            }
        }

        await db.SaveChangesAsync(ct);
        return new InspectionDto(ins.Id, ins.InspectionNumber, ins.StockItemId, ins.ItemLabel, ins.Stage, ins.ReferenceNumber, ins.Result, ins.Notes, ins.InspectedAt);
    }
}

public sealed record CloseNcrCommand(Guid NcrId, string RootCause, string CorrectiveAction) : ICommand;

public sealed class CloseNcrHandler(
    IQualityDbContext db,
    ITenantContext tenantContext,
    IDateTimeProvider clock) : IRequestHandler<CloseNcrCommand, Result>
{
    public async Task<Result> Handle(CloseNcrCommand request, CancellationToken ct)
    {
        var ncr = await db.Ncrs.FirstOrDefaultAsync(n => n.Id == request.NcrId, ct);
        if (ncr is null) return Error.NotFound("quality.ncr.not_found", "NCR not found.");

        var res = ncr.CloseCapa(request.RootCause, request.CorrectiveAction, clock.UtcNow);
        if (res.IsFailure) return res;

        db.StageIntegrationEvent(new CapaClosed(tenantContext.TenantId, ncr.Id, ncr.Id));
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record GetInspectionsQuery : IQuery<IReadOnlyList<InspectionDto>>;
public sealed class GetInspectionsHandler(IQualityDbContext db) : IRequestHandler<GetInspectionsQuery, Result<IReadOnlyList<InspectionDto>>>
{
    public async Task<Result<IReadOnlyList<InspectionDto>>> Handle(GetInspectionsQuery request, CancellationToken ct) =>
        await db.Inspections.AsNoTracking().OrderByDescending(i => i.InspectedAt).Take(100)
            .Select(i => new InspectionDto(i.Id, i.InspectionNumber, i.StockItemId, i.ItemLabel, i.Stage, i.ReferenceNumber, i.Result, i.Notes, i.InspectedAt))
            .ToListAsync(ct);
}

public sealed record GetNcrsQuery : IQuery<IReadOnlyList<NcrDto>>;
public sealed class GetNcrsHandler(IQualityDbContext db) : IRequestHandler<GetNcrsQuery, Result<IReadOnlyList<NcrDto>>>
{
    public async Task<Result<IReadOnlyList<NcrDto>>> Handle(GetNcrsQuery request, CancellationToken ct) =>
        await db.Ncrs.AsNoTracking().OrderByDescending(n => n.CreatedAt).Take(100)
            .Select(n => new NcrDto(n.Id, n.NcrNumber, n.InspectionId, n.DefectCode, n.Severity, n.RootCause, n.CorrectiveAction, n.Status, n.ClosedAt))
            .ToListAsync(ct);
}
