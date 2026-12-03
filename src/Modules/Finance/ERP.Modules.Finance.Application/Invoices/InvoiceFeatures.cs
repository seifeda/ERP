using ERP.Modules.Finance.Application.Abstractions;
using ERP.Modules.Finance.Contracts.Events;
using ERP.Modules.Finance.Domain.Invoices;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Finance.Application.Invoices;

public sealed record InvoiceDto(
    Guid Id,
    string InvoiceNumber,
    InvoiceType Type,
    string PartyName,
    DateOnly IssueDate,
    DateOnly DueDate,
    string Currency,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal BalanceDue,
    InvoiceStatus Status,
    string? Notes);

public sealed record PaymentDto(
    Guid Id,
    string PaymentNumber,
    Guid InvoiceId,
    decimal Amount,
    string Currency,
    PaymentMethod Method,
    DateTimeOffset PaidAt,
    string? Reference);

public sealed record CreateInvoiceCommand(
    InvoiceType Type,
    string PartyName,
    DateOnly IssueDate,
    DateOnly DueDate,
    decimal TotalAmount,
    string Currency = "USD",
    bool IssueImmediately = true,
    string? Notes = null) : ICommand<InvoiceDto>;

public sealed class CreateInvoiceValidator : AbstractValidator<CreateInvoiceCommand>
{
    public CreateInvoiceValidator()
    {
        RuleFor(x => x.PartyName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.TotalAmount).GreaterThan(0);
        RuleFor(x => x.Currency).NotEmpty().Length(3);
    }
}

public sealed class CreateInvoiceHandler(
    IFinanceDbContext db,
    ITenantContext tenantContext) : IRequestHandler<CreateInvoiceCommand, Result<InvoiceDto>>
{
    public async Task<Result<InvoiceDto>> Handle(CreateInvoiceCommand request, CancellationToken ct)
    {
        var count = await db.Invoices.CountAsync(ct);
        var prefix = request.Type == InvoiceType.Receivable ? "AR" : "AP";
        var number = $"{prefix}-{request.IssueDate:yyyyMM}-{count + 1:D4}";

        var created = Invoice.Create(
            tenantContext.TenantId,
            number,
            request.Type,
            request.PartyName,
            request.IssueDate,
            request.DueDate,
            request.TotalAmount,
            request.Currency,
            notes: request.Notes);

        if (created.IsFailure)
        {
            return created.Error;
        }

        var invoice = created.Value;
        if (request.IssueImmediately)
        {
            invoice.Issue();
        }

        db.Invoices.Add(invoice);
        await db.SaveChangesAsync(ct);

        return ToDto(invoice);
    }

    internal static InvoiceDto ToDto(Invoice i) => new(
        i.Id, i.InvoiceNumber, i.Type, i.PartyName, i.IssueDate, i.DueDate,
        i.Currency, i.TotalAmount, i.PaidAmount, i.BalanceDue, i.Status, i.Notes);
}

public sealed record IssueInvoiceCommand(Guid InvoiceId) : ICommand;

public sealed class IssueInvoiceHandler(IFinanceDbContext db) : IRequestHandler<IssueInvoiceCommand, Result>
{
    public async Task<Result> Handle(IssueInvoiceCommand request, CancellationToken ct)
    {
        var invoice = await db.Invoices.FirstOrDefaultAsync(i => i.Id == request.InvoiceId, ct);
        if (invoice is null)
        {
            return Error.NotFound("finance.invoice.not_found", "Invoice was not found.");
        }

        var res = invoice.Issue();
        if (res.IsFailure)
        {
            return res;
        }

        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record RecordPaymentCommand(
    Guid InvoiceId,
    decimal Amount,
    PaymentMethod Method,
    string? Reference = null) : ICommand<PaymentDto>;

public sealed class RecordPaymentValidator : AbstractValidator<RecordPaymentCommand>
{
    public RecordPaymentValidator()
    {
        RuleFor(x => x.InvoiceId).NotEmpty();
        RuleFor(x => x.Amount).GreaterThan(0);
    }
}

public sealed class RecordPaymentHandler(
    IFinanceDbContext db,
    ITenantContext tenantContext,
    IDateTimeProvider clock) : IRequestHandler<RecordPaymentCommand, Result<PaymentDto>>
{
    public async Task<Result<PaymentDto>> Handle(RecordPaymentCommand request, CancellationToken ct)
    {
        var invoice = await db.Invoices.FirstOrDefaultAsync(i => i.Id == request.InvoiceId, ct);
        if (invoice is null)
        {
            return Error.NotFound("finance.invoice.not_found", "Invoice was not found.");
        }

        var applyResult = invoice.ApplyPayment(request.Amount);
        if (applyResult.IsFailure)
        {
            return applyResult.Error;
        }

        var count = await db.Payments.CountAsync(ct);
        var paymentNumber = $"PAY-{clock.TodayUtc:yyyyMM}-{count + 1:D4}";
        var paymentResult = Payment.Create(
            tenantContext.TenantId,
            paymentNumber,
            invoice.Id,
            request.Amount,
            invoice.Currency,
            request.Method,
            clock.UtcNow,
            request.Reference);

        if (paymentResult.IsFailure)
        {
            return paymentResult.Error;
        }

        var payment = paymentResult.Value;
        db.Payments.Add(payment);
        db.StageIntegrationEvent(new InvoicePaid(
            tenantContext.TenantId,
            invoice.Id,
            payment.Id,
            invoice.InvoiceNumber,
            payment.Amount,
            payment.Currency));

        await db.SaveChangesAsync(ct);

        return new PaymentDto(
            payment.Id,
            payment.PaymentNumber,
            payment.InvoiceId,
            payment.Amount,
            payment.Currency,
            payment.Method,
            payment.PaidAt,
            payment.Reference);
    }
}

public sealed record GetInvoicesQuery(InvoiceType? Type = null) : IQuery<IReadOnlyList<InvoiceDto>>;

public sealed class GetInvoicesHandler(IFinanceDbContext db)
    : IRequestHandler<GetInvoicesQuery, Result<IReadOnlyList<InvoiceDto>>>
{
    public async Task<Result<IReadOnlyList<InvoiceDto>>> Handle(GetInvoicesQuery request, CancellationToken ct)
    {
        var query = db.Invoices.AsNoTracking().AsQueryable();
        if (request.Type is { } type)
        {
            query = query.Where(i => i.Type == type);
        }

        var items = await query
            .OrderByDescending(i => i.IssueDate)
            .ThenByDescending(i => i.InvoiceNumber)
            .Take(100)
            .ToListAsync(ct);

        return items.Select(CreateInvoiceHandler.ToDto).ToList();
    }
}
