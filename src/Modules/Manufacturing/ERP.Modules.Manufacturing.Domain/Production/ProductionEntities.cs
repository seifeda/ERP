using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Manufacturing.Domain.Production;

public enum ProductionOrderStatus
{
    Planned = 0,
    Released = 1,
    Completed = 2,
    Cancelled = 3
}

public sealed class WorkCenter : AggregateRoot, IAuditable
{
    private WorkCenter()
    {
    }

    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public decimal CapacityPerHour { get; private set; }
    public bool IsActive { get; private set; } = true;

    public static Result<WorkCenter> Create(Guid tenantId, string code, string name, decimal capacityPerHour)
    {
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
        {
            return Error.Validation("manufacturing.wc.invalid", "Work center code and name are required.");
        }

        if (capacityPerHour <= 0m)
        {
            return Error.Validation("manufacturing.wc.capacity_invalid", "Capacity per hour must be positive.");
        }

        var wc = new WorkCenter
        {
            Code = code.Trim().ToUpperInvariant(),
            Name = name.Trim(),
            CapacityPerHour = decimal.Round(capacityPerHour, 2, MidpointRounding.AwayFromZero),
            IsActive = true
        };
        wc.AssignTenant(tenantId);
        return wc;
    }
}

public sealed class BomLine : Entity
{
    private BomLine()
    {
    }

    internal BomLine(Guid bomId, Guid componentStockItemId, string componentLabel, decimal qtyRequired)
    {
        BomId = bomId;
        ComponentStockItemId = componentStockItemId;
        ComponentLabel = componentLabel;
        QtyRequired = decimal.Round(qtyRequired, 4, MidpointRounding.AwayFromZero);
    }

    public Guid BomId { get; private set; }
    public Guid ComponentStockItemId { get; private set; }
    public string ComponentLabel { get; private set; } = string.Empty;
    public decimal QtyRequired { get; private set; }
}

public sealed class Bom : AggregateRoot, IAuditable
{
    private readonly List<BomLine> _lines = [];

    private Bom()
    {
    }

    public string Code { get; private set; } = string.Empty;
    public Guid ProductStockItemId { get; private set; }
    public string ProductLabel { get; private set; } = string.Empty;
    public int Version { get; private set; } = 1;
    public bool IsActive { get; private set; } = true;
    public IReadOnlyCollection<BomLine> Lines => _lines.AsReadOnly();

    public static Result<Bom> Create(Guid tenantId, string code, Guid productStockItemId, string productLabel, int version = 1)
    {
        if (string.IsNullOrWhiteSpace(code) || productStockItemId == Guid.Empty)
        {
            return Error.Validation("manufacturing.bom.invalid", "BOM code and finished product SKU are required.");
        }

        var bom = new Bom
        {
            Code = code.Trim().ToUpperInvariant(),
            ProductStockItemId = productStockItemId,
            ProductLabel = productLabel.Trim(),
            Version = Math.Max(1, version),
            IsActive = true
        };
        bom.AssignTenant(tenantId);
        return bom;
    }

    public Result AddComponent(Guid componentStockItemId, string componentLabel, decimal qtyRequired)
    {
        if (componentStockItemId == Guid.Empty || qtyRequired <= 0m)
        {
            return Error.Validation("manufacturing.bom.line_invalid", "Component SKU and positive quantity are required.");
        }

        _lines.Add(new BomLine(Id, componentStockItemId, componentLabel.Trim(), qtyRequired));
        return Result.Success();
    }
}

public sealed class ProductionOrder : AggregateRoot, IAuditable
{
    private ProductionOrder()
    {
    }

    public string OrderNumber { get; private set; } = string.Empty;
    public Guid BomId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public decimal TargetQty { get; private set; }
    public decimal CompletedQty { get; private set; }
    public decimal ScrapQty { get; private set; }
    public ProductionOrderStatus Status { get; private set; } = ProductionOrderStatus.Planned;
    public DateTimeOffset? ReleasedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }

    public static Result<ProductionOrder> Create(
        Guid tenantId,
        string orderNumber,
        Guid bomId,
        Guid warehouseId,
        decimal targetQty)
    {
        if (bomId == Guid.Empty || warehouseId == Guid.Empty || targetQty <= 0m)
        {
            return Error.Validation("manufacturing.order.invalid", "BOM, warehouse, and positive target quantity are required.");
        }

        var order = new ProductionOrder
        {
            OrderNumber = orderNumber.Trim().ToUpperInvariant(),
            BomId = bomId,
            WarehouseId = warehouseId,
            TargetQty = decimal.Round(targetQty, 4, MidpointRounding.AwayFromZero),
            Status = ProductionOrderStatus.Planned
        };
        order.AssignTenant(tenantId);
        return order;
    }

    public Result Release(DateTimeOffset now)
    {
        if (Status != ProductionOrderStatus.Planned)
        {
            return Error.Conflict("manufacturing.order.not_planned", "Only planned orders can be released.");
        }

        Status = ProductionOrderStatus.Released;
        ReleasedAt = now;
        return Result.Success();
    }

    public Result Complete(decimal completedQty, decimal scrapQty, DateTimeOffset now)
    {
        if (Status != ProductionOrderStatus.Released)
        {
            return Error.Conflict("manufacturing.order.not_released", "Only released orders can be completed.");
        }

        if (completedQty <= 0m || scrapQty < 0m)
        {
            return Error.Validation("manufacturing.order.qty_invalid", "Completed quantity must be positive and scrap non-negative.");
        }

        CompletedQty = decimal.Round(completedQty, 4, MidpointRounding.AwayFromZero);
        ScrapQty = decimal.Round(scrapQty, 4, MidpointRounding.AwayFromZero);
        Status = ProductionOrderStatus.Completed;
        CompletedAt = now;
        return Result.Success();
    }
}
