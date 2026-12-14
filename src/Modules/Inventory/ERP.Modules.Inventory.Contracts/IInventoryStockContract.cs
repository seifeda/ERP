using ERP.SharedKernel.Results;

namespace ERP.Modules.Inventory.Contracts;

public interface IInventoryStockContract
{
    Task<Result> ReceiveStockAsync(
        Guid stockItemId,
        Guid warehouseId,
        decimal quantity,
        string reference,
        IReadOnlyCollection<string>? serialNumbers = null,
        CancellationToken ct = default);

    Task<Result> ReserveStockAsync(
        Guid stockItemId,
        Guid warehouseId,
        decimal quantity,
        string reference,
        CancellationToken ct = default);

    Task<Result> CreateReservationPickWaveAsync(string reference, Guid warehouseId, CancellationToken ct = default);

    Task<bool> IsReservationPickWavePostedAsync(string reference, Guid warehouseId, CancellationToken ct = default);

    Task<Result> ReleaseReservationsAsync(string reference, Guid warehouseId, CancellationToken ct = default);

    Task<Result> ConsumeStockAsync(
        Guid stockItemId,
        Guid warehouseId,
        decimal quantity,
        string reference,
        CancellationToken ct = default);

    Task<Result> QuarantineStockAsync(
        Guid stockItemId,
        Guid warehouseId,
        decimal quantity,
        string reference,
        CancellationToken ct = default);

    Task<decimal> GetOnHandQuantityAsync(
        Guid stockItemId,
        Guid? warehouseId = null,
        CancellationToken ct = default);
}
