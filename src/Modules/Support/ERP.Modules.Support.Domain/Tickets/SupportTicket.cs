using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Support.Domain.Tickets;

public enum TicketPriority { Low = 1, Normal = 2, High = 3, Critical = 4 }
public enum TicketStatus { Open = 0, Escalated = 1, Resolved = 2 }

public sealed class SupportTicket : AggregateRoot, IAuditable
{
    private SupportTicket() { }

    public string TicketNumber { get; private set; } = string.Empty;
    public string CustomerName { get; private set; } = string.Empty;
    public string Subject { get; private set; } = string.Empty;
    public TicketPriority Priority { get; private set; } = TicketPriority.Normal;
    public TicketStatus Status { get; private set; } = TicketStatus.Open;
    public DateTimeOffset SlaDueAt { get; private set; }

    public static Result<SupportTicket> Open(
        Guid tenantId,
        string ticketNumber,
        string customerName,
        string subject,
        TicketPriority priority,
        DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(customerName) || string.IsNullOrWhiteSpace(subject))
            return Error.Validation("support.ticket.invalid", "Customer name and subject are required.");

        var slaHours = priority switch
        {
            TicketPriority.Critical => 4,
            TicketPriority.High => 8,
            TicketPriority.Normal => 24,
            _ => 48
        };

        var t = new SupportTicket
        {
            TicketNumber = ticketNumber.Trim().ToUpperInvariant(),
            CustomerName = customerName.Trim(),
            Subject = subject.Trim(),
            Priority = priority,
            Status = TicketStatus.Open,
            SlaDueAt = now.AddHours(slaHours)
        };
        t.AssignTenant(tenantId);
        return t;
    }

    public Result Escalate()
    {
        if (Status == TicketStatus.Resolved) return Error.Conflict("support.ticket.resolved", "Resolved tickets cannot be escalated.");
        Status = TicketStatus.Escalated;
        Priority = TicketPriority.Critical;
        return Result.Success();
    }

    public Result Resolve()
    {
        if (Status == TicketStatus.Resolved) return Error.Conflict("support.ticket.already_resolved", "Ticket is already resolved.");
        Status = TicketStatus.Resolved;
        return Result.Success();
    }
}
