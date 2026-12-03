using ERP.SharedKernel.Messaging;

namespace ERP.Modules.Finance.Contracts.Events;

public sealed record JournalPosted(
    Guid TenantId,
    Guid JournalEntryId,
    string EntryNumber,
    string Reference,
    DateOnly EntryDate,
    string Currency,
    decimal TotalDebit,
    decimal TotalCredit)
    : IntegrationEvent(TenantId, "finance", "journal-posted");

public sealed record FiscalPeriodClosed(
    Guid TenantId,
    Guid PeriodId,
    int Year,
    int Month)
    : IntegrationEvent(TenantId, "finance", "fiscal-period-closed");

public sealed record InvoicePaid(
    Guid TenantId,
    Guid InvoiceId,
    Guid PaymentId,
    string InvoiceNumber,
    decimal Amount,
    string Currency)
    : IntegrationEvent(TenantId, "finance", "invoice-paid");
