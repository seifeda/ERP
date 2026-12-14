using ERP.Modules.Finance.Contracts;
using ERP.Modules.Sales.Application.Abstractions;
using ERP.Modules.Sales.Application.Orders;
using ERP.Modules.Sales.Domain.Commercial;
using ERP.Modules.Sales.Domain.Orders;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Sales.Application.Commercial;

public sealed record QuotationLineInput(Guid StockItemId, string ItemLabel, decimal Quantity, decimal UnitPrice, decimal DiscountPct = 0m);
public sealed record QuotationLineDto(Guid Id, Guid StockItemId, string ItemLabel, decimal Quantity, decimal UnitPrice, decimal DiscountPct, decimal LineTotal);
public sealed record SalesQuotationDto(
    Guid Id,
    string QuoteNumber,
    Guid CustomerId,
    string CustomerName,
    Guid WarehouseId,
    DateOnly ValidUntil,
    string Currency,
    QuotationStatus Status,
    decimal TotalAmount,
    Guid? ConvertedSalesOrderId,
    IReadOnlyList<QuotationLineDto> Lines);

public sealed record RmaDto(
    Guid Id,
    string RmaNumber,
    Guid SalesOrderId,
    string OrderNumber,
    Guid CustomerId,
    string CustomerName,
    string Reason,
    decimal CreditAmount,
    string Currency,
    RmaStatus Status,
    Guid? FinanceCreditInvoiceId);

public sealed record CreateSalesQuotationCommand(
    Guid CustomerId,
    Guid WarehouseId,
    DateOnly ValidUntil,
    string Currency,
    IReadOnlyList<QuotationLineInput> Lines) : ICommand<SalesQuotationDto>;

public sealed class CreateSalesQuotationValidator : AbstractValidator<CreateSalesQuotationCommand>
{
    public CreateSalesQuotationValidator()
    {
        RuleFor(x => x.CustomerId).NotEmpty();
        RuleFor(x => x.WarehouseId).NotEmpty();
        RuleFor(x => x.Currency).NotEmpty().Length(3);
        RuleFor(x => x.Lines).NotEmpty();
    }
}

public sealed class CreateSalesQuotationHandler(
    ISalesDbContext db,
    ITenantContext tenantContext,
    IDateTimeProvider clock) : IRequestHandler<CreateSalesQuotationCommand, Result<SalesQuotationDto>>
{
    public async Task<Result<SalesQuotationDto>> Handle(CreateSalesQuotationCommand request, CancellationToken ct)
    {
        var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.CustomerId, ct);
        if (customer is null) return Error.NotFound("sales.customer.not_found", "Customer was not found.");

        var count = await db.SalesQuotations.CountAsync(ct);
        var quoteNumber = $"QT-{clock.TodayUtc:yyyyMM}-{count + 1:D4}";

        var created = SalesQuotation.Create(
            tenantContext.TenantId,
            quoteNumber,
            customer.Id,
            request.WarehouseId,
            request.ValidUntil,
            request.Currency,
            request.Lines.Select(l => (l.StockItemId, l.ItemLabel, l.Quantity, l.UnitPrice, l.DiscountPct)));

        if (created.IsFailure) return created.Error;

        db.SalesQuotations.Add(created.Value);
        await db.SaveChangesAsync(ct);
        return ToDto(created.Value, customer.Name);
    }

    internal static SalesQuotationDto ToDto(SalesQuotation q, string customerName) => new(
        q.Id, q.QuoteNumber, q.CustomerId, customerName, q.WarehouseId, q.ValidUntil,
        q.Currency, q.Status, q.TotalAmount, q.ConvertedSalesOrderId,
        q.Lines.Select(l => new QuotationLineDto(l.Id, l.StockItemId, l.ItemLabel, l.Quantity, l.UnitPrice, l.DiscountPct, l.LineTotal)).ToList());
}

public sealed record ConvertQuotationToOrderCommand(Guid QuotationId) : ICommand<SalesOrderDto>;

public sealed class ConvertQuotationToOrderHandler(
    ISalesDbContext db,
    ITenantContext tenantContext,
    IDateTimeProvider clock) : IRequestHandler<ConvertQuotationToOrderCommand, Result<SalesOrderDto>>
{
    public async Task<Result<SalesOrderDto>> Handle(ConvertQuotationToOrderCommand request, CancellationToken ct)
    {
        var quote = await db.SalesQuotations.Include(q => q.Lines).FirstOrDefaultAsync(q => q.Id == request.QuotationId, ct);
        if (quote is null) return Error.NotFound("sales.quote.not_found", "Quotation was not found.");

        var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == quote.CustomerId, ct);
        if (customer is null) return Error.NotFound("sales.customer.not_found", "Customer was not found.");

        var orderCount = await db.SalesOrders.CountAsync(ct);
        var orderNumber = $"SO-{clock.TodayUtc:yyyyMM}-{orderCount + 1:D4}";

        var orderCreated = SalesOrder.CreateDraft(tenantContext.TenantId, orderNumber, quote.CustomerId, quote.WarehouseId, clock.TodayUtc, quote.Currency);
        if (orderCreated.IsFailure) return orderCreated.Error;

        var order = orderCreated.Value;
        foreach (var l in quote.Lines)
        {
            var addRes = order.AddLine(l.StockItemId, l.ItemLabel, l.Quantity, l.UnitPrice, l.DiscountPct);
            if (addRes.IsFailure) return addRes.Error;
        }

        var markRes = quote.MarkConverted(order.Id, clock.TodayUtc);
        if (markRes.IsFailure) return markRes.Error;

        db.SalesOrders.Add(order);
        await db.SaveChangesAsync(ct);
        return CreateSalesOrderHandler.ToDto(order, customer.Name);
    }
}

public sealed record GetSalesQuotationsQuery : IQuery<IReadOnlyList<SalesQuotationDto>>;
public sealed class GetSalesQuotationsHandler(ISalesDbContext db)
    : IRequestHandler<GetSalesQuotationsQuery, Result<IReadOnlyList<SalesQuotationDto>>>
{
    public async Task<Result<IReadOnlyList<SalesQuotationDto>>> Handle(GetSalesQuotationsQuery request, CancellationToken ct)
    {
        var quotes = await db.SalesQuotations.AsNoTracking().Include(q => q.Lines)
            .OrderByDescending(q => q.ValidUntil).Take(100).ToListAsync(ct);
        var customers = await db.Customers.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        return quotes.Select(q => CreateSalesQuotationHandler.ToDto(q, customers.GetValueOrDefault(q.CustomerId, string.Empty))).ToList();
    }
}

public sealed record CreateRmaCommand(Guid SalesOrderId, string Reason, decimal CreditAmount) : ICommand<RmaDto>;

public sealed class CreateRmaValidator : AbstractValidator<CreateRmaCommand>
{
    public CreateRmaValidator()
    {
        RuleFor(x => x.SalesOrderId).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(400);
        RuleFor(x => x.CreditAmount).GreaterThan(0m);
    }
}

public sealed class CreateRmaHandler(
    ISalesDbContext db,
    ITenantContext tenantContext,
    IDateTimeProvider clock) : IRequestHandler<CreateRmaCommand, Result<RmaDto>>
{
    public async Task<Result<RmaDto>> Handle(CreateRmaCommand request, CancellationToken ct)
    {
        var order = await db.SalesOrders.Include(o => o.Lines).AsNoTracking().FirstOrDefaultAsync(o => o.Id == request.SalesOrderId, ct);
        if (order is null) return Error.NotFound("sales.order.not_found", "Sales order was not found.");
        if (request.CreditAmount > order.TotalAmount)
            return Error.Validation("sales.rma.exceeds_order", "Credit amount cannot exceed the original sales order total.");

        var customerName = await db.Customers.AsNoTracking().Where(c => c.Id == order.CustomerId).Select(c => c.Name).FirstOrDefaultAsync(ct) ?? string.Empty;
        var count = await db.ReturnAuthorizations.CountAsync(ct);
        var rmaNumber = $"RMA-{clock.TodayUtc:yyyyMM}-{count + 1:D4}";

        var created = ReturnAuthorization.Create(tenantContext.TenantId, rmaNumber, order.Id, order.CustomerId, request.Reason, request.CreditAmount, order.Currency);
        if (created.IsFailure) return created.Error;

        db.ReturnAuthorizations.Add(created.Value);
        await db.SaveChangesAsync(ct);
        var r = created.Value;
        return new RmaDto(r.Id, r.RmaNumber, r.SalesOrderId, order.OrderNumber, r.CustomerId, customerName, r.Reason, r.CreditAmount, r.Currency, r.Status, r.FinanceCreditInvoiceId);
    }
}

public sealed record ApproveRmaCommand(Guid RmaId) : ICommand<RmaDto>;

public sealed class ApproveRmaHandler(
    ISalesDbContext db,
    IFinancePostingContract financePosting,
    IDateTimeProvider clock) : IRequestHandler<ApproveRmaCommand, Result<RmaDto>>
{
    public async Task<Result<RmaDto>> Handle(ApproveRmaCommand request, CancellationToken ct)
    {
        var rma = await db.ReturnAuthorizations.FirstOrDefaultAsync(r => r.Id == request.RmaId, ct);
        if (rma is null) return Error.NotFound("sales.rma.not_found", "RMA was not found.");

        var customerName = await db.Customers.AsNoTracking().Where(c => c.Id == rma.CustomerId).Select(c => c.Name).FirstOrDefaultAsync(ct) ?? "Customer";
        var orderNumber = await db.SalesOrders.AsNoTracking().Where(o => o.Id == rma.SalesOrderId).Select(o => o.OrderNumber).FirstOrDefaultAsync(ct) ?? string.Empty;

        var creditRes = await financePosting.CreatePayableInvoiceAsync(
            customerName,
            clock.TodayUtc,
            clock.TodayUtc.AddDays(15),
            rma.CreditAmount,
            rma.Currency,
            $"Credit Memo / Refund for {rma.RmaNumber} (Sales Order {orderNumber}): {rma.Reason}",
            ct);

        if (creditRes.IsFailure) return creditRes.Error;

        var approveRes = rma.ApproveAndCredit(creditRes.Value);
        if (approveRes.IsFailure) return approveRes.Error;

        await db.SaveChangesAsync(ct);
        return new RmaDto(rma.Id, rma.RmaNumber, rma.SalesOrderId, orderNumber, rma.CustomerId, customerName, rma.Reason, rma.CreditAmount, rma.Currency, rma.Status, rma.FinanceCreditInvoiceId);
    }
}

public sealed record GetRmasQuery : IQuery<IReadOnlyList<RmaDto>>;
public sealed class GetRmasHandler(ISalesDbContext db)
    : IRequestHandler<GetRmasQuery, Result<IReadOnlyList<RmaDto>>>
{
    public async Task<Result<IReadOnlyList<RmaDto>>> Handle(GetRmasQuery request, CancellationToken ct)
    {
        var rmas = await db.ReturnAuthorizations.AsNoTracking().OrderByDescending(r => r.RmaNumber).Take(100).ToListAsync(ct);
        var customers = await db.Customers.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var orders = await db.SalesOrders.AsNoTracking().ToDictionaryAsync(o => o.Id, o => o.OrderNumber, ct);

        return rmas.Select(r => new RmaDto(
            r.Id, r.RmaNumber, r.SalesOrderId, orders.GetValueOrDefault(r.SalesOrderId, string.Empty),
            r.CustomerId, customers.GetValueOrDefault(r.CustomerId, string.Empty),
            r.Reason, r.CreditAmount, r.Currency, r.Status, r.FinanceCreditInvoiceId)).ToList();
    }
}
