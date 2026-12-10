using ERP.Modules.Inventory.Contracts;
using ERP.Modules.Procurement.Application.Abstractions;
using ERP.Modules.Procurement.Contracts.Events;
using ERP.Modules.Procurement.Domain.Orders;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Procurement.Application.Orders;

public sealed record PoLineInput(Guid StockItemId, string ItemLabel, decimal Quantity, decimal UnitPrice);

public sealed record PoLineDto(Guid Id, Guid StockItemId, string ItemLabel, decimal Quantity, decimal ReceivedQuantity, decimal UnitPrice, decimal LineTotal);

public sealed record PurchaseOrderDto(
    Guid Id,
    string PoNumber,
    Guid VendorId,
    string VendorName,
    DateOnly OrderDate,
    string Currency,
    PurchaseOrderStatus Status,
    decimal TotalAmount,
    IReadOnlyList<PoLineDto> Lines);

public sealed record GoodsReceiptDto(
    Guid Id,
    string ReceiptNumber,
    Guid PurchaseOrderId,
    string PoNumber,
    Guid WarehouseId,
    Guid StockItemId,
    decimal QuantityReceived,
    decimal TotalValue,
    DateTimeOffset ReceivedAt);

public sealed record CreatePurchaseOrderCommand(
    Guid VendorId,
    DateOnly OrderDate,
    string Currency,
    IReadOnlyList<PoLineInput> Lines,
    bool ApproveImmediately = false) : ICommand<PurchaseOrderDto>;

public sealed class CreatePurchaseOrderValidator : AbstractValidator<CreatePurchaseOrderCommand>
{
    public CreatePurchaseOrderValidator()
    {
        RuleFor(x => x.VendorId).NotEmpty();
        RuleFor(x => x.Currency).NotEmpty().Length(3);
        RuleFor(x => x.Lines).NotEmpty();
    }
}

public sealed class CreatePurchaseOrderHandler(
    IProcurementDbContext db,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IRequestHandler<CreatePurchaseOrderCommand, Result<PurchaseOrderDto>>
{
    public async Task<Result<PurchaseOrderDto>> Handle(CreatePurchaseOrderCommand request, CancellationToken ct)
    {
        var vendor = await db.Vendors.FirstOrDefaultAsync(v => v.Id == request.VendorId, ct);
        if (vendor is null)
        {
            return Error.NotFound("procurement.vendor.not_found", "Vendor was not found.");
        }

        var count = await db.PurchaseOrders.CountAsync(ct);
        var poNumber = $"PO-{request.OrderDate:yyyyMM}-{count + 1:D4}";

        var draft = PurchaseOrder.CreateDraft(tenantContext.TenantId, poNumber, vendor.Id, request.OrderDate, request.Currency);
        if (draft.IsFailure)
        {
            return draft.Error;
        }

        var po = draft.Value;
        foreach (var l in request.Lines)
        {
            var addRes = po.AddLine(l.StockItemId, l.ItemLabel, l.Quantity, l.UnitPrice);
            if (addRes.IsFailure)
            {
                return addRes.Error;
            }
        }

        if (request.ApproveImmediately)
        {
            var appRes = po.Approve(clock.UtcNow, currentUser.UserId);
            if (appRes.IsFailure)
            {
                return appRes.Error;
            }

            db.StageIntegrationEvent(new PurchaseOrderApproved(
                tenantContext.TenantId, po.Id, po.PoNumber, po.VendorId, po.TotalAmount, po.Currency));
        }

        db.PurchaseOrders.Add(po);
        await db.SaveChangesAsync(ct);

        return ToDto(po, vendor.Name);
    }

    internal static PurchaseOrderDto ToDto(PurchaseOrder po, string vendorName) => new(
        po.Id,
        po.PoNumber,
        po.VendorId,
        vendorName,
        po.OrderDate,
        po.Currency,
        po.Status,
        po.TotalAmount,
        po.Lines.Select(l => new PoLineDto(l.Id, l.StockItemId, l.ItemLabel, l.Quantity, l.ReceivedQuantity, l.UnitPrice, l.LineTotal)).ToList());
}

public sealed record ApprovePurchaseOrderCommand(Guid PurchaseOrderId) : ICommand;

public sealed class ApprovePurchaseOrderHandler(
    IProcurementDbContext db,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IRequestHandler<ApprovePurchaseOrderCommand, Result>
{
    public async Task<Result> Handle(ApprovePurchaseOrderCommand request, CancellationToken ct)
    {
        var po = await db.PurchaseOrders.Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == request.PurchaseOrderId, ct);
        if (po is null)
        {
            return Error.NotFound("procurement.po.not_found", "Purchase order was not found.");
        }

        var res = po.Approve(clock.UtcNow, currentUser.UserId);
        if (res.IsFailure)
        {
            return res;
        }

        db.StageIntegrationEvent(new PurchaseOrderApproved(
            tenantContext.TenantId, po.Id, po.PoNumber, po.VendorId, po.TotalAmount, po.Currency));

        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record ReceiveGoodsCommand(
    Guid PurchaseOrderId,
    Guid WarehouseId,
    Guid StockItemId,
    decimal Quantity,
    IReadOnlyCollection<string>? SerialNumbers = null) : ICommand<GoodsReceiptDto>;

public sealed class ReceiveGoodsValidator : AbstractValidator<ReceiveGoodsCommand>
{
    public ReceiveGoodsValidator()
    {
        RuleFor(x => x.PurchaseOrderId).NotEmpty();
        RuleFor(x => x.WarehouseId).NotEmpty();
        RuleFor(x => x.StockItemId).NotEmpty();
        RuleFor(x => x.Quantity).GreaterThan(0);
        RuleFor(x => x.SerialNumbers).Must(x => x is null || x.Count <= 500).WithMessage("A receipt can include at most 500 serial numbers.");
    }
}

public sealed class ReceiveGoodsHandler(
    IProcurementDbContext db,
    IInventoryStockContract inventory,
    ITenantContext tenantContext,
    IDateTimeProvider clock) : IRequestHandler<ReceiveGoodsCommand, Result<GoodsReceiptDto>>
{
    public async Task<Result<GoodsReceiptDto>> Handle(ReceiveGoodsCommand request, CancellationToken ct)
    {
        var po = await db.PurchaseOrders.Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == request.PurchaseOrderId, ct);
        if (po is null)
        {
            return Error.NotFound("procurement.po.not_found", "Purchase order was not found.");
        }

        var line = po.Lines.FirstOrDefault(l => l.StockItemId == request.StockItemId);
        if (line is null)
        {
            return Error.NotFound("procurement.po.line_not_found", "Stock item is not on this purchase order.");
        }

        var recRes = po.ReceiveLine(request.StockItemId, request.Quantity);
        if (recRes.IsFailure)
        {
            return recRes.Error;
        }

        var count = await db.GoodsReceipts.CountAsync(ct);
        var grNumber = $"GR-{clock.TodayUtc:yyyyMM}-{count + 1:D4}";

        var stockRes = await inventory.ReceiveStockAsync(request.StockItemId, request.WarehouseId, request.Quantity, grNumber, request.SerialNumbers, ct);
        if (stockRes.IsFailure)
        {
            return stockRes.Error;
        }

        var gr = GoodsReceipt.Create(
            tenantContext.TenantId,
            grNumber,
            po.Id,
            request.WarehouseId,
            request.StockItemId,
            request.Quantity,
            request.Quantity * line.UnitPrice,
            clock.UtcNow);

        db.GoodsReceipts.Add(gr);
        db.StageIntegrationEvent(new GoodsReceived(tenantContext.TenantId, gr.Id, po.Id, request.WarehouseId, gr.ReceivedAt));
        await db.SaveChangesAsync(ct);

        return new GoodsReceiptDto(gr.Id, gr.ReceiptNumber, po.Id, po.PoNumber, gr.WarehouseId, gr.StockItemId, gr.QuantityReceived, gr.TotalValue, gr.ReceivedAt);
    }
}

public sealed record GetPurchaseOrdersQuery : IQuery<IReadOnlyList<PurchaseOrderDto>>;

public sealed class GetPurchaseOrdersHandler(IProcurementDbContext db)
    : IRequestHandler<GetPurchaseOrdersQuery, Result<IReadOnlyList<PurchaseOrderDto>>>
{
    public async Task<Result<IReadOnlyList<PurchaseOrderDto>>> Handle(GetPurchaseOrdersQuery request, CancellationToken ct)
    {
        var orders = await db.PurchaseOrders.AsNoTracking().Include(p => p.Lines).OrderByDescending(p => p.OrderDate).Take(100).ToListAsync(ct);
        var vendors = await db.Vendors.AsNoTracking().ToDictionaryAsync(v => v.Id, v => v.Name, ct);

        return orders.Select(po => CreatePurchaseOrderHandler.ToDto(po, vendors.GetValueOrDefault(po.VendorId, string.Empty))).ToList();
    }
}

public sealed record GetGoodsReceiptsQuery : IQuery<IReadOnlyList<GoodsReceiptDto>>;

public sealed class GetGoodsReceiptsHandler(IProcurementDbContext db)
    : IRequestHandler<GetGoodsReceiptsQuery, Result<IReadOnlyList<GoodsReceiptDto>>>
{
    public async Task<Result<IReadOnlyList<GoodsReceiptDto>>> Handle(GetGoodsReceiptsQuery request, CancellationToken ct)
    {
        var receipts = await db.GoodsReceipts.AsNoTracking().OrderByDescending(r => r.ReceivedAt).Take(100).ToListAsync(ct);
        var pos = await db.PurchaseOrders.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.PoNumber, ct);

        return receipts.Select(r => new GoodsReceiptDto(
            r.Id, r.ReceiptNumber, r.PurchaseOrderId, pos.GetValueOrDefault(r.PurchaseOrderId, string.Empty),
            r.WarehouseId, r.StockItemId, r.QuantityReceived, r.TotalValue, r.ReceivedAt)).ToList();
    }
}
