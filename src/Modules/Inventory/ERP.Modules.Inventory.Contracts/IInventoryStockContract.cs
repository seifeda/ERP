using ERP.SharedKernel.Results;

namespace ERP.Modules.Inventory.Contracts;

public interface IInventoryStockContract
{
    Task<Result> ReceiveStockAsync(
        Guid stockItemId,
        Guid warehouseId,
        decimal quantity,
        string reference,
        CancellationToken ct = default);

    Task<Result> ReserveStockAsync(
        Guid stockItemId,
        Guid warehouseId,
        decimal quantity,
        string reference,
        CancellationToken ct = default);
}
