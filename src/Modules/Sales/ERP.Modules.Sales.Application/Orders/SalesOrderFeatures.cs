using ERP.Modules.Finance.Contracts;
using ERP.Modules.Inventory.Contracts;
using ERP.Modules.Sales.Application.Abstractions;
using ERP.Modules.Sales.Contracts.Events;
using ERP.Modules.Sales.Domain.Orders;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Sales.Application.Orders;

public sealed record SalesOrderLineInput(Guid StockItemId, string ItemLabel, decimal Quantity, decimal UnitPrice, decimal DiscountPct = 0m);

public sealed record SalesOrderLineDto(Guid Id, Guid StockItemId, string ItemLabel, decimal Quantity, decimal UnitPrice, decimal DiscountPct, decimal LineTotal);

public sealed record SalesOrderDto(
    Guid Id,
    string OrderNumber,
    Guid CustomerId,
    string CustomerName,
    Guid WarehouseId,
    DateOnly OrderDate,
    string Currency,
    SalesOrderStatus Status,
    decimal TotalAmount,
    IReadOnlyList<SalesOrderLineDto> Lines);

public sealed record CreateSalesOrderCommand(
    Guid CustomerId,
    Guid WarehouseId,
    DateOnly OrderDate,
    string Currency,
    IReadOnlyList<SalesOrderLineInput> Lines) : ICommand<SalesOrderDto>;

public sealed class CreateSalesOrderValidator : AbstractValidator<CreateSalesOrderCommand>
{
    public CreateSalesOrderValidator()
    {
        RuleFor(x => x.CustomerId).NotEmpty();
        RuleFor(x => x.WarehouseId).NotEmpty();
        RuleFor(x => x.Currency).NotEmpty().Length(3);
        RuleFor(x => x.Lines).NotEmpty();
    }
}

public sealed class CreateSalesOrderHandler(
    ISalesDbContext db,
    ITenantContext tenantContext) : IRequestHandler<CreateSalesOrderCommand, Result<SalesOrderDto>>
{
    public async Task<Result<SalesOrderDto>> Handle(CreateSalesOrderCommand request, CancellationToken ct)
    {
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == request.CustomerId, ct);
        if (customer is null)
        {
            return Error.NotFound("sales.customer.not_found", "Customer was not found.");
        }

        var count = await db.SalesOrders.CountAsync(ct);
        var orderNumber = $"SO-{request.OrderDate:yyyyMM}-{count + 1:D4}";

        var draft = SalesOrder.CreateDraft(tenantContext.TenantId, orderNumber, customer.Id, request.WarehouseId, request.OrderDate, request.Currency);
        if (draft.IsFailure)
        {
            return draft.Error;
        }

        var order = draft.Value;
        foreach (var l in request.Lines)
        {
            var addRes = order.AddLine(l.StockItemId, l.ItemLabel, l.Quantity, l.UnitPrice, l.DiscountPct);
            if (addRes.IsFailure)
            {
                return addRes.Error;
            }
        }

        db.SalesOrders.Add(order);
        await db.SaveChangesAsync(ct);
        return ToDto(order, customer.Name);
    }

    internal static SalesOrderDto ToDto(SalesOrder o, string customerName) => new(
        o.Id, o.OrderNumber, o.CustomerId, customerName, o.WarehouseId, o.OrderDate,
        o.Currency, o.Status, o.TotalAmount,
        o.Lines.Select(l => new SalesOrderLineDto(l.Id, l.StockItemId, l.ItemLabel, l.Quantity, l.UnitPrice, l.DiscountPct, l.LineTotal)).ToList());
}

public sealed record ConfirmSalesOrderCommand(Guid OrderId) : ICommand;

public sealed class ConfirmSalesOrderHandler(
    ISalesDbContext db,
    IInventoryStockContract inventory,
    ITenantContext tenantContext,
    IDateTimeProvider clock) : IRequestHandler<ConfirmSalesOrderCommand, Result>
{
    public async Task<Result> Handle(ConfirmSalesOrderCommand request, CancellationToken ct)
    {
        var order = await db.SalesOrders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == request.OrderId, ct);
        if (order is null)
        {
            return Error.NotFound("sales.order.not_found", "Sales order was not found.");
        }

        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == order.CustomerId, ct);
        if (customer is null)
        {
            return Error.NotFound("sales.customer.not_found", "Customer was not found.");
        }

        var creditRes = customer.CheckAndAddExposure(order.TotalAmount);
        if (creditRes.IsFailure)
        {
            return creditRes;
        }

        foreach (var line in order.Lines)
        {
            var reserveRes = await inventory.ReserveStockAsync(line.StockItemId, order.WarehouseId, line.Quantity, order.OrderNumber, ct);
            if (reserveRes.IsFailure)
            {
                await inventory.ReleaseReservationsAsync(order.OrderNumber, order.WarehouseId, ct);
                return reserveRes;
            }
        }

        var confirmRes = order.Confirm(clock.UtcNow);
        if (confirmRes.IsFailure)
        {
            await inventory.ReleaseReservationsAsync(order.OrderNumber, order.WarehouseId, ct);
            return confirmRes;
        }

        var pickWaveRes = await inventory.CreateReservationPickWaveAsync(order.OrderNumber, order.WarehouseId, ct);
        if (pickWaveRes.IsFailure)
        {
            await inventory.ReleaseReservationsAsync(order.OrderNumber, order.WarehouseId, ct);
            return pickWaveRes;
        }

        db.StageIntegrationEvent(new SalesOrderConfirmed(
            tenantContext.TenantId, order.Id, order.OrderNumber, order.CustomerId, order.TotalAmount, order.Currency));

        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record ShipSalesOrderCommand(Guid OrderId) : ICommand;

public sealed class ShipSalesOrderHandler(
    ISalesDbContext db,
    IInventoryStockContract inventory,
    IFinancePostingContract financePosting,
    ITenantContext tenantContext,
    IDateTimeProvider clock) : IRequestHandler<ShipSalesOrderCommand, Result>
{
    public async Task<Result> Handle(ShipSalesOrderCommand request, CancellationToken ct)
    {
        var order = await db.SalesOrders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == request.OrderId, ct);
        if (order is null)
        {
            return Error.NotFound("sales.order.not_found", "Sales order was not found.");
        }

        if (!await inventory.IsReservationPickWavePostedAsync(order.OrderNumber, order.WarehouseId, ct))
            return Error.Conflict("sales.order.picking_incomplete", "Complete and post this order's inventory pick wave before shipping.");

        var shipRes = order.Ship(clock.UtcNow);
        if (shipRes.IsFailure)
        {
            return shipRes;
        }

        db.StageIntegrationEvent(new OrderShipped(tenantContext.TenantId, order.Id, order.OrderNumber, clock.UtcNow));
        await db.SaveChangesAsync(ct);

        if (order.TotalAmount > 0m)
        {
            var customerName = await db.Customers.AsNoTracking()
                .Where(c => c.Id == order.CustomerId)
                .Select(c => c.Name)
                .FirstOrDefaultAsync(ct) ?? "Customer";

            await financePosting.CreateReceivableInvoiceAsync(
                customerName,
                clock.TodayUtc,
                clock.TodayUtc.AddDays(30),
                order.TotalAmount,
                order.Currency,
                $"Auto-generated AR invoice on shipment of Sales Order {order.OrderNumber}",
                ct);
        }

        return Result.Success();
    }
}

public sealed record GetSalesOrdersQuery : IQuery<IReadOnlyList<SalesOrderDto>>;

public sealed class GetSalesOrdersHandler(ISalesDbContext db)
    : IRequestHandler<GetSalesOrdersQuery, Result<IReadOnlyList<SalesOrderDto>>>
{
    public async Task<Result<IReadOnlyList<SalesOrderDto>>> Handle(GetSalesOrdersQuery request, CancellationToken ct)
    {
        var orders = await db.SalesOrders.AsNoTracking().Include(o => o.Lines).OrderByDescending(o => o.OrderDate).Take(100).ToListAsync(ct);
        var customers = await db.Customers.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        return orders.Select(o => CreateSalesOrderHandler.ToDto(o, customers.GetValueOrDefault(o.CustomerId, string.Empty))).ToList();
    }
}
