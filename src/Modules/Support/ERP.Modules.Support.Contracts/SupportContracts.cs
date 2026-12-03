using ERP.SharedKernel.Messaging;

namespace ERP.Modules.Support.Contracts;

public static class SupportPermissions
{
    public const string TicketsRead = "support.tickets.read";
    public const string TicketsWrite = "support.tickets.write";
}

public sealed record TicketEscalated(Guid TenantId, Guid TicketId, string TicketNumber, string Priority)
    : IntegrationEvent(TenantId, "support", "ticket-escalated");

public sealed record TicketResolved(Guid TenantId, Guid TicketId, string TicketNumber)
    : IntegrationEvent(TenantId, "support", "ticket-resolved");
