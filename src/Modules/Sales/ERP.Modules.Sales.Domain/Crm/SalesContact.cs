using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Sales.Domain.Crm;

public sealed class SalesContact : AggregateRoot, IAuditable
{
    private SalesContact() { }
    public Guid? CustomerId { get; private set; }
    public string FullName { get; private set; } = string.Empty;
    public string? JobTitle { get; private set; }
    public string? Email { get; private set; }
    public string? Phone { get; private set; }

    public static Result<SalesContact> Create(Guid tenantId, string name, Guid? customerId, string? title, string? email, string? phone)
    {
        if (string.IsNullOrWhiteSpace(name)) return Error.Validation("sales.contact.name_required", "Contact name is required.");
        var contact = new SalesContact { CustomerId = customerId, FullName = name.Trim(), JobTitle = Clean(title), Email = Clean(email)?.ToLowerInvariant(), Phone = Clean(phone) };
        contact.AssignTenant(tenantId);
        return contact;
    }
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
