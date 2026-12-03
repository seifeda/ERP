using ERP.Modules.Inventory.Application.Abstractions;
using ERP.Modules.Inventory.Application.Stock;
using ERP.Modules.Inventory.Contracts;
using ERP.Modules.Inventory.Contracts.Events;
using ERP.Modules.Inventory.Domain.Stock;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Inventory.Infrastructure.Services;

public sealed class InventoryStockContractService(
    ISender sender,
    IInventoryDbContext db,
    ITenantContext tenantContext) : IInventoryStockContract
{
    public Task<Result> ReceiveStockAsync(
        Guid stockItemId,
        Guid warehouseId,
        decimal quantity,
        string reference,
        CancellationToken ct = default)
    {
        if (quantity <= 0m)
        {
            return Task.FromResult(Result.Failure(Error.Validation("inventory.receive.qty_invalid", "Receipt quantity must be positive.")));
        }

        return sender.Send(new AdjustStockCommand(stockItemId, warehouseId, quantity, reference), ct);
    }

    public async Task<Result> ReserveStockAsync(
        Guid stockItemId,
        Guid warehouseId,
        decimal quantity,
        string reference,
        CancellationToken ct = default)
    {
        if (quantity <= 0m)
        {
            return Error.Validation("inventory.reserve.qty_invalid", "Reservation quantity must be positive.");
        }

        var balance = await db.StockBalances.FirstOrDefaultAsync(
            b => b.StockItemId == stockItemId && b.WarehouseId == warehouseId && b.BinCode == "DEFAULT",
            ct);

        if (balance is null)
        {
            return Error.Conflict("inventory.stock.unavailable", "No stock balance exists in the selected warehouse.");
        }

        var res = balance.Reserve(quantity);
        if (res.IsFailure)
        {
            return res;
        }

        db.StageIntegrationEvent(new StockReserved(tenantContext.TenantId, stockItemId, warehouseId, quantity, reference));
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}
