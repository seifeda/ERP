using ERP.Modules.Assets.Contracts;
using ERP.Modules.Assets.Domain.FixedAssets;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Assets.Application.FixedAssets;

public interface IAssetsDbContext
{
    DbSet<FixedAsset> FixedAssets { get; }
    DbSet<MaintenanceWorkOrder> MaintenanceWorkOrders { get; }
    void StageIntegrationEvent(IIntegrationEvent integrationEvent);
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public sealed record AssetDto(Guid Id, string AssetTag, string Name, string Category, decimal AcquisitionCost, decimal AccumulatedDepreciation, decimal NetBookValue, int UsefulLifeMonths, AssetStatus Status);

public sealed record AcquireAssetCommand(string AssetTag, string Name, string Category, decimal AcquisitionCost, decimal SalvageValue, int UsefulLifeMonths, DateOnly AcquiredAt) : ICommand<AssetDto>;
public sealed class AcquireAssetValidator : AbstractValidator<AcquireAssetCommand>
{
    public AcquireAssetValidator()
    {
        RuleFor(x => x.AssetTag).NotEmpty().MaximumLength(32);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.AcquisitionCost).GreaterThan(0);
        RuleFor(x => x.UsefulLifeMonths).GreaterThan(0);
    }
}

public sealed class AcquireAssetHandler(IAssetsDbContext db, ITenantContext tenantContext)
    : IRequestHandler<AcquireAssetCommand, Result<AssetDto>>
{
    public async Task<Result<AssetDto>> Handle(AcquireAssetCommand request, CancellationToken ct)
    {
        var tag = request.AssetTag.Trim().ToUpperInvariant();
        if (await db.FixedAssets.AnyAsync(a => a.AssetTag == tag, ct))
            return Error.Conflict("assets.asset.duplicate", $"Asset tag '{tag}' already exists.");

        var res = FixedAsset.Acquire(tenantContext.TenantId, tag, request.Name, request.Category, request.AcquisitionCost, request.SalvageValue, request.UsefulLifeMonths, request.AcquiredAt);
        if (res.IsFailure) return res.Error;

        var a = res.Value;
        db.FixedAssets.Add(a);
        await db.SaveChangesAsync(ct);
        return new AssetDto(a.Id, a.AssetTag, a.Name, a.Category, a.AcquisitionCost, a.AccumulatedDepreciation, a.NetBookValue, a.UsefulLifeMonths, a.Status);
    }
}

public sealed record RunDepreciationCommand : ICommand<decimal>;
public sealed class RunDepreciationHandler(IAssetsDbContext db, ITenantContext tenantContext)
    : IRequestHandler<RunDepreciationCommand, Result<decimal>>
{
    public async Task<Result<decimal>> Handle(RunDepreciationCommand request, CancellationToken ct)
    {
        var assets = await db.FixedAssets.Where(a => a.Status == AssetStatus.Active).ToListAsync(ct);
        decimal total = 0m;
        int count = 0;
        foreach (var a in assets)
        {
            var charge = a.DepreciateOneMonth();
            if (charge > 0m) { total += charge; count++; }
        }

        if (total > 0m)
        {
            db.StageIntegrationEvent(new DepreciationPosted(tenantContext.TenantId, count, total));
            await db.SaveChangesAsync(ct);
        }

        return total;
    }
}

public sealed record GetAssetsQuery : IQuery<IReadOnlyList<AssetDto>>;
public sealed class GetAssetsHandler(IAssetsDbContext db) : IRequestHandler<GetAssetsQuery, Result<IReadOnlyList<AssetDto>>>
{
    public async Task<Result<IReadOnlyList<AssetDto>>> Handle(GetAssetsQuery request, CancellationToken ct) =>
        await db.FixedAssets.AsNoTracking().OrderBy(a => a.AssetTag)
            .Select(a => new AssetDto(a.Id, a.AssetTag, a.Name, a.Category, a.AcquisitionCost, a.AccumulatedDepreciation, a.NetBookValue, a.UsefulLifeMonths, a.Status))
            .ToListAsync(ct);
}
