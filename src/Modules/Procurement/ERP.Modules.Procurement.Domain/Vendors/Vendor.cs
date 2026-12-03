using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Procurement.Domain.Vendors;

public sealed class Vendor : AggregateRoot, IAuditable
{
    private Vendor()
    {
    }

    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string? TaxId { get; private set; }
    public string? Email { get; private set; }
    public int Rating { get; private set; } = 5;
    public bool IsActive { get; private set; } = true;

    public static Result<Vendor> Create(
        Guid tenantId,
        string code,
        string name,
        string? taxId = null,
        string? email = null)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return Error.Validation("procurement.vendor.code_required", "Vendor code is required.");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return Error.Validation("procurement.vendor.name_required", "Vendor name is required.");
        }

        var vendor = new Vendor
        {
            Code = code.Trim().ToUpperInvariant(),
            Name = name.Trim(),
            TaxId = taxId?.Trim(),
            Email = email?.Trim().ToLowerInvariant(),
            Rating = 5,
            IsActive = true
        };
        vendor.AssignTenant(tenantId);
        return vendor;
    }
}
