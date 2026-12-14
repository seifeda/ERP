using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Support.Domain.Tickets;

public sealed class KnowledgeArticle : AggregateRoot, IAuditable
{
    private KnowledgeArticle() { }

    public string Code { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string Category { get; private set; } = string.Empty;
    public string Body { get; private set; } = string.Empty;
    public bool IsPublished { get; private set; } = true;

    public static Result<KnowledgeArticle> Create(Guid tenantId, string code, string title, string category, string body)
    {
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(body))
            return Error.Validation("support.kb.invalid", "Title and body are required.");

        var entity = new KnowledgeArticle
        {
            Code = code.Trim().ToUpperInvariant(),
            Title = title.Trim(),
            Category = string.IsNullOrWhiteSpace(category) ? "General" : category.Trim(),
            Body = body.Trim(),
            IsPublished = true
        };
        entity.AssignTenant(tenantId);
        return entity;
    }
}

public sealed class WarrantyRecord : AggregateRoot, IAuditable
{
    private WarrantyRecord() { }

    public string SerialNumber { get; private set; } = string.Empty;
    public string CustomerName { get; private set; } = string.Empty;
    public string ProductName { get; private set; } = string.Empty;
    public DateOnly StartDate { get; private set; }
    public DateOnly EndDate { get; private set; }

    public static Result<WarrantyRecord> Create(Guid tenantId, string serialNumber, string customerName, string productName, DateOnly startDate, DateOnly endDate)
    {
        if (string.IsNullOrWhiteSpace(serialNumber) || string.IsNullOrWhiteSpace(customerName))
            return Error.Validation("support.warranty.invalid", "Serial number and customer name are required.");
        if (endDate <= startDate)
            return Error.Validation("support.warranty.dates_invalid", "Warranty end date must be after start date.");

        var entity = new WarrantyRecord
        {
            SerialNumber = serialNumber.Trim().ToUpperInvariant(),
            CustomerName = customerName.Trim(),
            ProductName = productName.Trim(),
            StartDate = startDate,
            EndDate = endDate
        };
        entity.AssignTenant(tenantId);
        return entity;
    }
}

public enum FieldServiceStatus { Scheduled = 1, Completed = 2 }

public sealed class FieldServiceDispatch : AggregateRoot, IAuditable
{
    private FieldServiceDispatch() { }

    public string DispatchNumber { get; private set; } = string.Empty;
    public Guid? TicketId { get; private set; }
    public string CustomerName { get; private set; } = string.Empty;
    public string TechnicianName { get; private set; } = string.Empty;
    public string SiteAddress { get; private set; } = string.Empty;
    public DateOnly ScheduledDate { get; private set; }
    public FieldServiceStatus Status { get; private set; } = FieldServiceStatus.Scheduled;

    public static Result<FieldServiceDispatch> Create(Guid tenantId, string number, Guid? ticketId, string customerName, string technicianName, string siteAddress, DateOnly scheduledDate)
    {
        if (string.IsNullOrWhiteSpace(customerName) || string.IsNullOrWhiteSpace(technicianName))
            return Error.Validation("support.dispatch.invalid", "Customer and technician names are required.");

        var entity = new FieldServiceDispatch
        {
            DispatchNumber = number.Trim(),
            TicketId = ticketId,
            CustomerName = customerName.Trim(),
            TechnicianName = technicianName.Trim(),
            SiteAddress = siteAddress.Trim(),
            ScheduledDate = scheduledDate,
            Status = FieldServiceStatus.Scheduled
        };
        entity.AssignTenant(tenantId);
        return entity;
    }

    public void Complete() => Status = FieldServiceStatus.Completed;
}
