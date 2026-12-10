using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Inventory.Domain.Stock;

public enum PickWaveStatus { Open = 1, Posted = 2 }

public sealed class PickWave : AggregateRoot, IAuditable
{
    private PickWave() { }
    public string Number { get; private set; } = string.Empty;
    public string Reference { get; private set; } = string.Empty;
    public Guid WarehouseId { get; private set; }
    public bool IsReservationPick { get; private set; }
    public PickWaveStatus Status { get; private set; }
    public DateTimeOffset? PostedAt { get; private set; }

    public static PickWave Create(Guid tenantId, string number, string reference, Guid warehouseId, bool isReservationPick = false)
    {
        var wave = new PickWave { Number = number.Trim().ToUpperInvariant(), Reference = reference.Trim(), WarehouseId = warehouseId, IsReservationPick = isReservationPick, Status = PickWaveStatus.Open };
        wave.AssignTenant(tenantId);
        return wave;
    }

    public Result Post(DateTimeOffset now)
    {
        if (Status != PickWaveStatus.Open) return Error.Conflict("inventory.pick_wave.not_open", "This pick wave is already posted.");
        Status = PickWaveStatus.Posted;
        PostedAt = now;
        return Result.Success();
    }
}

public sealed class PickWaveLine : AggregateRoot, IAuditable
{
    private PickWaveLine() { }
    public Guid PickWaveId { get; private set; }
    public Guid StockBalanceId { get; private set; }
    public Guid StockItemId { get; private set; }
    public Guid? StockReservationId { get; private set; }
    public string BinCode { get; private set; } = "DEFAULT";
    public string? LotNumber { get; private set; }
    public DateOnly? ExpirationDate { get; private set; }
    public decimal SuggestedQuantity { get; private set; }
    public decimal? PickedQuantity { get; private set; }
    public string? SuggestedSerialNumbers { get; private set; }
    public string? PickedSerialNumbers { get; private set; }

    public static PickWaveLine Create(Guid tenantId, Guid waveId, StockBalance balance, decimal quantity, IEnumerable<string>? serials = null, Guid? reservationId = null)
    {
        var line = new PickWaveLine
        {
            PickWaveId = waveId, StockBalanceId = balance.Id, StockItemId = balance.StockItemId, StockReservationId = reservationId,
            BinCode = balance.BinCode, LotNumber = balance.LotNumber, ExpirationDate = balance.ExpirationDate,
            SuggestedQuantity = quantity, SuggestedSerialNumbers = Serialize(serials)
        };
        line.AssignTenant(tenantId);
        return line;
    }

    public Result RecordQuantity(decimal quantity)
    {
        if (quantity < 0m || quantity > SuggestedQuantity)
            return Error.Validation("inventory.pick_wave.quantity_invalid", "Picked quantity must be between zero and the suggested quantity for this bin.");
        PickedQuantity = decimal.Round(quantity, 4, MidpointRounding.AwayFromZero);
        PickedSerialNumbers = null;
        return Result.Success();
    }

    public Result RecordSerials(IEnumerable<string> serialNumbers)
    {
        var values = serialNumbers.Select(x => x.Trim().ToUpperInvariant()).ToArray();
        if (values.Any(x => string.IsNullOrWhiteSpace(x) || x.Length > 100 || x.Contains('\r') || x.Contains('\n')))
            return Error.Validation("inventory.pick_wave.serial_invalid", "Each scanned serial must be a non-empty value of at most 100 characters.");
        if (values.Distinct(StringComparer.OrdinalIgnoreCase).Count() != values.Length)
            return Error.Validation("inventory.pick_wave.serial_duplicate", "A serial can only be scanned once on a pick line.");
        var suggested = GetSuggestedSerials().ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (values.Length > SuggestedQuantity || values.Any(x => !suggested.Contains(x)))
            return Error.Validation("inventory.pick_wave.serial_unplanned", "Scanned serials must be within the suggested pick quantity and assigned bin/lot.");
        PickedSerialNumbers = string.Join('\n', values);
        PickedQuantity = values.Length;
        return Result.Success();
    }

    public IReadOnlyList<string> GetSuggestedSerials() => Split(SuggestedSerialNumbers);
    public IReadOnlyList<string> GetPickedSerials() => Split(PickedSerialNumbers);
    private static string? Serialize(IEnumerable<string>? values)
    {
        var serials = values?.Select(x => x.Trim().ToUpperInvariant()).Where(x => x.Length > 0).ToArray() ?? [];
        return serials.Length == 0 ? null : string.Join('\n', serials);
    }
    private static string[] Split(string? values) => string.IsNullOrWhiteSpace(values) ? [] : values.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
