using ERP.SharedKernel.Results;

namespace ERP.Modules.Finance.Contracts;

public interface IFinancePostingContract
{
    Task<Result<Guid>> CreateReceivableInvoiceAsync(
        string partyName,
        DateOnly issueDate,
        DateOnly dueDate,
        decimal totalAmount,
        string currency,
        string? notes = null,
        CancellationToken ct = default);

    Task<Result<Guid>> CreatePayableInvoiceAsync(
        string partyName,
        DateOnly issueDate,
        DateOnly dueDate,
        decimal totalAmount,
        string currency,
        string? notes = null,
        CancellationToken ct = default);
}
