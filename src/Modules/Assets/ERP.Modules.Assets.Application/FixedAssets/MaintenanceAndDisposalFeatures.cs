using ERP.Modules.Assets.Domain.FixedAssets;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Assets.Application.FixedAssets;

public sealed record MaintenanceWorkOrderDto(Guid Id, string WorkOrderNumber, Guid AssetId, string AssetTag, string AssetName, string Description, DateOnly ScheduledDate, decimal EstimatedCost, MaintenanceStatus Status);
public sealed record AssetDisposalResultDto(Guid AssetId, string AssetTag, decimal Proceeds, decimal GainOrLoss);

public sealed record ScheduleMaintenanceCommand(Guid AssetId, string Description, DateOnly ScheduledDate, decimal EstimatedCost) : ICommand<MaintenanceWorkOrderDto>;
public sealed class ScheduleMaintenanceHandler(IAssetsDbContext db, ITenantContext tenantContext, IDateTimeProvider clock)
    : IRequestHandler<ScheduleMaintenanceCommand, Result<MaintenanceWorkOrderDto>>
{
    public async Task<Result<MaintenanceWorkOrderDto>> Handle(ScheduleMaintenanceCommand request, CancellationToken ct)
    {
        var asset = await db.FixedAssets.AsNoTracking().FirstOrDefaultAsync(a => a.Id == request.AssetId, ct);
        if (asset is null) return Error.NotFound("assets.asset.not_found", "Fixed asset not found.");

        var count = await db.MaintenanceWorkOrders.CountAsync(ct);
        var no = $"MWO-{clock.TodayUtc:yyyyMM}-{count + 1:D4}";
        var created = MaintenanceWorkOrder.Create(tenantContext.TenantId, no, asset.Id, request.Description, request.ScheduledDate, request.EstimatedCost);
        if (created.IsFailure) return created.Error;

        db.MaintenanceWorkOrders.Add(created.Value);
        await db.SaveChangesAsync(ct);
        var m = created.Value;
        return new MaintenanceWorkOrderDto(m.Id, m.WorkOrderNumber, m.AssetId, asset.AssetTag, asset.Name, m.Description, m.ScheduledDate, m.EstimatedCost, m.Status);
    }
}

public sealed record CompleteMaintenanceCommand(Guid WorkOrderId) : ICommand;
public sealed class CompleteMaintenanceHandler(IAssetsDbContext db) : IRequestHandler<CompleteMaintenanceCommand, Result>
{
    public async Task<Result> Handle(CompleteMaintenanceCommand request, CancellationToken ct)
    {
        var wo = await db.MaintenanceWorkOrders.FirstOrDefaultAsync(x => x.Id == request.WorkOrderId, ct);
        if (wo is null) return Error.NotFound("assets.maint.not_found", "Maintenance work order not found.");
        wo.Complete();
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record GetMaintenanceWorkOrdersQuery : IQuery<IReadOnlyList<MaintenanceWorkOrderDto>>;
public sealed class GetMaintenanceWorkOrdersHandler(IAssetsDbContext db) : IRequestHandler<GetMaintenanceWorkOrdersQuery, Result<IReadOnlyList<MaintenanceWorkOrderDto>>>
{
    public async Task<Result<IReadOnlyList<MaintenanceWorkOrderDto>>> Handle(GetMaintenanceWorkOrdersQuery request, CancellationToken ct)
    {
        var items = await db.MaintenanceWorkOrders.AsNoTracking().OrderByDescending(x => x.ScheduledDate).Take(100).ToListAsync(ct);
        var assets = await db.FixedAssets.AsNoTracking().ToDictionaryAsync(a => a.Id, a => (a.AssetTag, a.Name), ct);
        return items.Select(m =>
        {
            assets.TryGetValue(m.AssetId, out var a);
            return new MaintenanceWorkOrderDto(m.Id, m.WorkOrderNumber, m.AssetId, a.AssetTag ?? string.Empty, a.Name ?? string.Empty, m.Description, m.ScheduledDate, m.EstimatedCost, m.Status);
        }).ToList();
    }
}

public sealed record DisposeAssetCommand(Guid AssetId, decimal Proceeds) : ICommand<AssetDisposalResultDto>;
public sealed class DisposeAssetHandler(IAssetsDbContext db) : IRequestHandler<DisposeAssetCommand, Result<AssetDisposalResultDto>>
{
    public async Task<Result<AssetDisposalResultDto>> Handle(DisposeAssetCommand request, CancellationToken ct)
    {
        var asset = await db.FixedAssets.FirstOrDefaultAsync(a => a.Id == request.AssetId, ct);
        if (asset is null) return Error.NotFound("assets.asset.not_found", "Fixed asset not found.");

        var res = asset.Dispose(request.Proceeds);
        if (res.IsFailure) return res.Error;

        await db.SaveChangesAsync(ct);
        return new AssetDisposalResultDto(asset.Id, asset.AssetTag, request.Proceeds, res.Value);
    }
}
