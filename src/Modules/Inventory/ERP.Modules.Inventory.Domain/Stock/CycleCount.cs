using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Inventory.Domain.Stock;

public enum CycleCountStatus { Open, Posted }

public sealed class CycleCount : AggregateRoot, IAuditable
{
    private CycleCount() { }
    public string Number { get; private set; } = string.Empty;
    public Guid WarehouseId { get; private set; }
    public CycleCountStatus Status { get; private set; }
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset? PostedAt { get; private set; }
    public string? PostedBy { get; private set; }

    public static Result<CycleCount> Create(Guid tenantId, string number, Guid warehouseId, DateTimeOffset startedAt)
    {
        if (string.IsNullOrWhiteSpace(number) || warehouseId == Guid.Empty)
            return Error.Validation("inventory.cycle_count.invalid", "Count number and warehouse are required.");
        var count = new CycleCount { Number = number.Trim().ToUpperInvariant(), WarehouseId = warehouseId, Status = CycleCountStatus.Open, StartedAt = startedAt };
        count.AssignTenant(tenantId);
        return count;
    }

    public Result Post(DateTimeOffset postedAt, string actor)
    {
        if (Status == CycleCountStatus.Posted) return Error.Conflict("inventory.cycle_count.posted", "Cycle count is already posted.");
        Status = CycleCountStatus.Posted;
        PostedAt = postedAt;
        PostedBy = string.IsNullOrWhiteSpace(actor) ? "system" : actor;
        return Result.Success();
    }
}

public sealed class CycleCountLine : AggregateRoot, IAuditable
{
    private CycleCountLine() { }
    public Guid CycleCountId { get; private set; }
    public Guid StockBalanceId { get; private set; }
    public Guid StockItemId { get; private set; }
    public string BinCode { get; private set; } = string.Empty;
    public string? LotNumber { get; private set; }
    public DateOnly? ExpirationDate { get; private set; }
    public decimal ExpectedQuantity { get; private set; }
    public decimal ExpectedReservedQuantity { get; private set; }
    public decimal? CountedQuantity { get; private set; }
    public string? ExpectedSerialNumbers { get; private set; }
    public string? CountedSerialNumbers { get; private set; }

    public static CycleCountLine Create(Guid tenantId, Guid countId, StockBalance balance, IEnumerable<string>? expectedSerialNumbers = null)
    {
        var line = new CycleCountLine
        {
            CycleCountId = countId,
            StockBalanceId = balance.Id,
            StockItemId = balance.StockItemId,
            BinCode = balance.BinCode,
            LotNumber = balance.LotNumber,
            ExpirationDate = balance.ExpirationDate,
            ExpectedQuantity = balance.QtyOnHand,
            ExpectedReservedQuantity = balance.QtyReserved,
            ExpectedSerialNumbers = SerializeSerials(expectedSerialNumbers)
        };
        line.AssignTenant(tenantId);
        return line;
    }

    public Result RecordCount(decimal quantity)
    {
        if (quantity < 0m) return Error.Validation("inventory.cycle_count.negative", "Counted quantity cannot be negative.");
        CountedQuantity = decimal.Round(quantity, 4, MidpointRounding.AwayFromZero);
        CountedSerialNumbers = null;
        return Result.Success();
    }

    public Result RecordSerialCount(IEnumerable<string> serialNumbers)
    {
        var serials = serialNumbers.Select(x => x.Trim().ToUpperInvariant()).ToArray();
        if (serials.Any(string.IsNullOrWhiteSpace) || serials.Any(x => x.Contains('\r') || x.Contains('\n') || x.Length > 100))
            return Error.Validation("inventory.cycle_count.serial_invalid", "Each scanned serial must be a non-empty value of at most 100 characters.");
        if (serials.Distinct(StringComparer.OrdinalIgnoreCase).Count() != serials.Length)
            return Error.Validation("inventory.cycle_count.serial_duplicate", "A serial number can only be scanned once in a count line.");
        CountedSerialNumbers = string.Join('\n', serials);
        CountedQuantity = serials.Length;
        return Result.Success();
    }

    public void RefreshSnapshot(StockBalance balance, IEnumerable<string>? expectedSerialNumbers = null)
    {
        ExpectedQuantity = balance.QtyOnHand;
        ExpectedReservedQuantity = balance.QtyReserved;
        BinCode = balance.BinCode;
        LotNumber = balance.LotNumber;
        ExpirationDate = balance.ExpirationDate;
        ExpectedSerialNumbers = SerializeSerials(expectedSerialNumbers);
        CountedQuantity = null;
        CountedSerialNumbers = null;
    }

    public IReadOnlyList<string> GetExpectedSerials() => DeserializeSerials(ExpectedSerialNumbers);
    public IReadOnlyList<string> GetCountedSerials() => DeserializeSerials(CountedSerialNumbers);

    private static string? SerializeSerials(IEnumerable<string>? serials)
    {
        var values = serials?.Select(x => x.Trim().ToUpperInvariant()).Where(x => x.Length > 0).ToArray() ?? [];
        return values.Length == 0 ? null : string.Join('\n', values);
    }

    private static string[] DeserializeSerials(string? serials) => string.IsNullOrWhiteSpace(serials)
        ? []
        : serials.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
