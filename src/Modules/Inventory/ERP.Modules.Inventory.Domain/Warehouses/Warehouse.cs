using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Inventory.Domain.Warehouses;

public sealed class Warehouse : AggregateRoot, IAuditable
{
    private Warehouse()
    {
    }

    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string? Address { get; private set; }
    public bool IsActive { get; private set; } = true;

    public static Result<Warehouse> Create(Guid tenantId, string code, string name, string? address = null)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return Error.Validation("inventory.warehouse.code_required", "Warehouse code is required.");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return Error.Validation("inventory.warehouse.name_required", "Warehouse name is required.");
        }

        var wh = new Warehouse
        {
            Code = code.Trim().ToUpperInvariant(),
            Name = name.Trim(),
            Address = address?.Trim(),
            IsActive = true
        };
        wh.AssignTenant(tenantId);
        return wh;
    }
}
