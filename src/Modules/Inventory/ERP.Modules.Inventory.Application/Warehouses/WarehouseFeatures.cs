using ERP.Modules.Inventory.Application.Abstractions;
using ERP.Modules.Inventory.Domain.Warehouses;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Inventory.Application.Warehouses;

public sealed record WarehouseDto(Guid Id, string Code, string Name, string? Address, bool IsActive);

public sealed record CreateWarehouseCommand(string Code, string Name, string? Address = null) : ICommand<WarehouseDto>;

public sealed class CreateWarehouseValidator : AbstractValidator<CreateWarehouseCommand>
{
    public CreateWarehouseValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(32);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
    }
}

public sealed class CreateWarehouseHandler(
    IInventoryDbContext db,
    ITenantContext tenantContext) : IRequestHandler<CreateWarehouseCommand, Result<WarehouseDto>>
{
    public async Task<Result<WarehouseDto>> Handle(CreateWarehouseCommand request, CancellationToken ct)
    {
        var code = request.Code.Trim().ToUpperInvariant();
        if (await db.Warehouses.AnyAsync(w => w.Code == code, ct))
        {
            return Error.Conflict("inventory.warehouse.duplicate", $"Warehouse '{code}' already exists.");
        }

        var created = Warehouse.Create(tenantContext.TenantId, code, request.Name, request.Address);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var wh = created.Value;
        db.Warehouses.Add(wh);
        await db.SaveChangesAsync(ct);

        return new WarehouseDto(wh.Id, wh.Code, wh.Name, wh.Address, wh.IsActive);
    }
}

public sealed record GetWarehousesQuery : IQuery<IReadOnlyList<WarehouseDto>>;

public sealed class GetWarehousesHandler(IInventoryDbContext db)
    : IRequestHandler<GetWarehousesQuery, Result<IReadOnlyList<WarehouseDto>>>
{
    public async Task<Result<IReadOnlyList<WarehouseDto>>> Handle(GetWarehousesQuery request, CancellationToken ct)
    {
        return await db.Warehouses
            .AsNoTracking()
            .OrderBy(w => w.Code)
            .Select(w => new WarehouseDto(w.Id, w.Code, w.Name, w.Address, w.IsActive))
            .ToListAsync(ct);
    }
}
