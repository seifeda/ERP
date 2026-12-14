using ERP.Modules.Finance.Application.Invoices;
using ERP.Modules.Finance.Contracts;
using ERP.Modules.Finance.Domain.Invoices;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Finance.Infrastructure.Services;

public sealed class FinancePostingContractService(ISender sender) : IFinancePostingContract
{
    public async Task<Result<Guid>> CreateReceivableInvoiceAsync(
        string partyName,
        DateOnly issueDate,
        DateOnly dueDate,
        decimal totalAmount,
        string currency,
        string? notes = null,
        CancellationToken ct = default)
    {
        var res = await sender.Send(
            new CreateInvoiceCommand(InvoiceType.Receivable, partyName, issueDate, dueDate, totalAmount, currency, IssueImmediately: true, Notes: notes),
            ct);
        return res.IsSuccess ? res.Value.Id : res.Error;
    }

    public async Task<Result<Guid>> CreatePayableInvoiceAsync(
        string partyName,
        DateOnly issueDate,
        DateOnly dueDate,
        decimal totalAmount,
        string currency,
        string? notes = null,
        CancellationToken ct = default)
    {
        var res = await sender.Send(
            new CreateInvoiceCommand(InvoiceType.Payable, partyName, issueDate, dueDate, totalAmount, currency, IssueImmediately: true, Notes: notes),
            ct);
        return res.IsSuccess ? res.Value.Id : res.Error;
    }
}
