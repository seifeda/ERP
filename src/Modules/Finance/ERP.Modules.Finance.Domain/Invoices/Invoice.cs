using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Finance.Domain.Invoices;

public enum InvoiceType
{
    Receivable = 1, // AR (Customer)
    Payable = 2     // AP (Vendor)
}

public enum InvoiceStatus
{
    Draft = 0,
    Issued = 1,
    PartiallyPaid = 2,
    Paid = 3,
    Void = 4
}

public enum PaymentMethod
{
    BankTransfer = 1,
    Check = 2,
    Cash = 3,
    Card = 4
}

public sealed class Invoice : AggregateRoot, IAuditable
{
    private Invoice()
    {
    }

    public string InvoiceNumber { get; private set; } = string.Empty;
    public InvoiceType Type { get; private set; }
    public Guid? PartyId { get; private set; }
    public string PartyName { get; private set; } = string.Empty;
    public DateOnly IssueDate { get; private set; }
    public DateOnly DueDate { get; private set; }
    public string Currency { get; private set; } = "USD";
    public decimal TotalAmount { get; private set; }
    public decimal PaidAmount { get; private set; }
    public InvoiceStatus Status { get; private set; } = InvoiceStatus.Draft;
    public string? Notes { get; private set; }

    public decimal BalanceDue => TotalAmount - PaidAmount;

    public static Result<Invoice> Create(
        Guid tenantId,
        string invoiceNumber,
        InvoiceType type,
        string partyName,
        DateOnly issueDate,
        DateOnly dueDate,
        decimal totalAmount,
        string currency = "USD",
        Guid? partyId = null,
        string? notes = null)
    {
        if (string.IsNullOrWhiteSpace(invoiceNumber))
        {
            return Error.Validation("finance.invoice.number_required", "Invoice number is required.");
        }

        if (string.IsNullOrWhiteSpace(partyName))
        {
            return Error.Validation("finance.invoice.party_required", "Customer or vendor name is required.");
        }

        if (dueDate < issueDate)
        {
            return Error.Validation("finance.invoice.due_date_invalid", "Due date cannot be earlier than issue date.");
        }

        if (totalAmount <= 0m)
        {
            return Error.Validation("finance.invoice.amount_invalid", "Invoice total amount must be greater than zero.");
        }

        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
        {
            return Error.Validation("finance.invoice.currency_invalid", "Currency must be a 3-letter ISO code.");
        }

        var invoice = new Invoice
        {
            InvoiceNumber = invoiceNumber.Trim().ToUpperInvariant(),
            Type = type,
            PartyId = partyId,
            PartyName = partyName.Trim(),
            IssueDate = issueDate,
            DueDate = dueDate,
            TotalAmount = decimal.Round(totalAmount, 4, MidpointRounding.AwayFromZero),
            PaidAmount = 0m,
            Currency = currency.Trim().ToUpperInvariant(),
            Status = InvoiceStatus.Draft,
            Notes = notes?.Trim()
        };
        invoice.AssignTenant(tenantId);

        return invoice;
    }

    public Result Issue()
    {
        if (Status != InvoiceStatus.Draft)
        {
            return Error.Conflict("finance.invoice.not_draft", $"Invoice {InvoiceNumber} is already {Status}.");
        }

        Status = InvoiceStatus.Issued;
        return Result.Success();
    }

    public Result ApplyPayment(decimal amount)
    {
        if (Status is InvoiceStatus.Draft or InvoiceStatus.Void)
        {
            return Error.Conflict("finance.invoice.cannot_pay", $"Cannot record payment on a {Status} invoice.");
        }

        if (Status == InvoiceStatus.Paid)
        {
            return Error.Conflict("finance.invoice.already_paid", $"Invoice {InvoiceNumber} is already fully paid.");
        }

        if (amount <= 0m)
        {
            return Error.Validation("finance.payment.amount_invalid", "Payment amount must be greater than zero.");
        }

        var rounded = decimal.Round(amount, 4, MidpointRounding.AwayFromZero);
        if (rounded > BalanceDue)
        {
            return Error.Validation(
                "finance.payment.exceeds_balance",
                $"Payment ({rounded:N2}) exceeds remaining balance ({BalanceDue:N2}).");
        }

        PaidAmount += rounded;
        Status = PaidAmount >= TotalAmount ? InvoiceStatus.Paid : InvoiceStatus.PartiallyPaid;
        return Result.Success();
    }
}

public sealed class Payment : AggregateRoot, IAuditable
{
    private Payment()
    {
    }

    public string PaymentNumber { get; private set; } = string.Empty;
    public Guid InvoiceId { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = "USD";
    public PaymentMethod Method { get; private set; }
    public DateTimeOffset PaidAt { get; private set; }
    public string? Reference { get; private set; }

    public static Result<Payment> Create(
        Guid tenantId,
        string paymentNumber,
        Guid invoiceId,
        decimal amount,
        string currency,
        PaymentMethod method,
        DateTimeOffset paidAt,
        string? reference = null)
    {
        if (invoiceId == Guid.Empty)
        {
            return Error.Validation("finance.payment.invoice_required", "Invoice is required.");
        }

        if (amount <= 0m)
        {
            return Error.Validation("finance.payment.amount_invalid", "Payment amount must be greater than zero.");
        }

        var payment = new Payment
        {
            PaymentNumber = paymentNumber.Trim().ToUpperInvariant(),
            InvoiceId = invoiceId,
            Amount = decimal.Round(amount, 4, MidpointRounding.AwayFromZero),
            Currency = currency.Trim().ToUpperInvariant(),
            Method = method,
            PaidAt = paidAt,
            Reference = reference?.Trim()
        };
        payment.AssignTenant(tenantId);

        return payment;
    }
}
