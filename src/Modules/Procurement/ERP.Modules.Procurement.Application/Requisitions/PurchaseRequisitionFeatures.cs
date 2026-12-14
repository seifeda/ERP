using ERP.Modules.Identity.Contracts;
using ERP.Modules.Procurement.Application.Abstractions;
using ERP.Modules.Procurement.Application.Orders;
using ERP.Modules.Procurement.Domain.Orders;
using ERP.Modules.Procurement.Domain.Requisitions;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using ERP.SharedKernel.Security;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Procurement.Application.Requisitions;

public sealed record PurchaseRequisitionLineInput(Guid StockItemId, string ItemLabel, decimal Quantity, decimal EstimatedUnitPrice);
public sealed record PurchaseRequisitionLineDto(Guid Id, Guid StockItemId, string ItemLabel, decimal Quantity, decimal EstimatedUnitPrice, decimal EstimatedTotal);
public sealed record PurchaseRequisitionDto(
    Guid Id,
    string RequisitionNumber,
    string Department,
    DateOnly NeededByDate,
    string? Justification,
    PurchaseRequisitionStatus Status,
    decimal EstimatedTotal,
    Guid? ConvertedPurchaseOrderId,
    IReadOnlyList<PurchaseRequisitionLineDto> Lines);

public sealed record CreatePurchaseRequisitionCommand(
    string Department,
    DateOnly NeededByDate,
    string? Justification,
    IReadOnlyList<PurchaseRequisitionLineInput> Lines) : ICommand<PurchaseRequisitionDto>;

public sealed class CreatePurchaseRequisitionValidator : AbstractValidator<CreatePurchaseRequisitionCommand>
{
    public CreatePurchaseRequisitionValidator()
    {
        RuleFor(x => x.Department).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Lines).NotEmpty();
    }
}

public sealed class CreatePurchaseRequisitionHandler(
    IProcurementDbContext db,
    ITenantContext tenantContext,
    IDateTimeProvider clock) : IRequestHandler<CreatePurchaseRequisitionCommand, Result<PurchaseRequisitionDto>>
{
    public async Task<Result<PurchaseRequisitionDto>> Handle(CreatePurchaseRequisitionCommand request, CancellationToken ct)
    {
        var count = await db.PurchaseRequisitions.CountAsync(ct);
        var number = $"PR-{clock.TodayUtc:yyyyMM}-{count + 1:D4}";

        var created = PurchaseRequisition.Create(
            tenantContext.TenantId,
            number,
            request.Department,
            request.NeededByDate,
            request.Justification,
            request.Lines.Select(l => (l.StockItemId, l.ItemLabel, l.Quantity, l.EstimatedUnitPrice)));

        if (created.IsFailure) return created.Error;

        db.PurchaseRequisitions.Add(created.Value);
        await db.SaveChangesAsync(ct);
        return ToDto(created.Value);
    }

    internal static PurchaseRequisitionDto ToDto(PurchaseRequisition r) => new(
        r.Id, r.RequisitionNumber, r.Department, r.NeededByDate, r.Justification,
        r.Status, r.EstimatedTotal, r.ConvertedPurchaseOrderId,
        r.Lines.Select(l => new PurchaseRequisitionLineDto(l.Id, l.StockItemId, l.ItemLabel, l.Quantity, l.EstimatedUnitPrice, l.EstimatedTotal)).ToList());
}

public sealed record ApprovePurchaseRequisitionCommand(Guid RequisitionId) : ICommand;

public sealed class ApprovePurchaseRequisitionHandler(
    IProcurementDbContext db,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    ITenantAccessContract tenantAccess) : IRequestHandler<ApprovePurchaseRequisitionCommand, Result>
{
    public async Task<Result> Handle(ApprovePurchaseRequisitionCommand request, CancellationToken ct)
    {
        var req = await db.PurchaseRequisitions.FirstOrDefaultAsync(x => x.Id == request.RequisitionId, ct);
        if (req is null) return Error.NotFound("procurement.req.not_found", "Purchase requisition was not found.");

        var makerCheckerEnabled = await tenantAccess.IsMakerCheckerEnabledAsync(tenantContext.TenantId, ct);
        var dualControl = MakerCheckerPolicy.EnsureDualControl(makerCheckerEnabled, req.CreatedBy, currentUser.UserId, "approving");
        if (dualControl.IsFailure) return dualControl;

        var res = req.Approve(clock.UtcNow, currentUser.UserId);
        if (res.IsFailure) return res;

        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record ConvertRequisitionToPoCommand(Guid RequisitionId, Guid VendorId, string Currency = "USD") : ICommand<PurchaseOrderDto>;

public sealed class ConvertRequisitionToPoHandler(
    IProcurementDbContext db,
    ITenantContext tenantContext,
    IDateTimeProvider clock) : IRequestHandler<ConvertRequisitionToPoCommand, Result<PurchaseOrderDto>>
{
    public async Task<Result<PurchaseOrderDto>> Handle(ConvertRequisitionToPoCommand request, CancellationToken ct)
    {
        var req = await db.PurchaseRequisitions.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == request.RequisitionId, ct);
        if (req is null) return Error.NotFound("procurement.req.not_found", "Purchase requisition was not found.");

        var vendor = await db.Vendors.AsNoTracking().FirstOrDefaultAsync(v => v.Id == request.VendorId, ct);
        if (vendor is null) return Error.NotFound("procurement.vendor.not_found", "Vendor was not found.");

        var poCount = await db.PurchaseOrders.CountAsync(ct);
        var poNumber = $"PO-{clock.TodayUtc:yyyyMM}-{poCount + 1:D4}";

        var poCreated = PurchaseOrder.CreateDraft(tenantContext.TenantId, poNumber, vendor.Id, clock.TodayUtc, request.Currency);
        if (poCreated.IsFailure) return poCreated.Error;

        var po = poCreated.Value;
        foreach (var line in req.Lines)
        {
            var addRes = po.AddLine(line.StockItemId, line.ItemLabel, line.Quantity, line.EstimatedUnitPrice);
            if (addRes.IsFailure) return addRes.Error;
        }

        var markRes = req.MarkConverted(po.Id);
        if (markRes.IsFailure) return markRes.Error;

        db.PurchaseOrders.Add(po);
        await db.SaveChangesAsync(ct);
        return CreatePurchaseOrderHandler.ToDto(po, vendor.Name);
    }
}

public sealed record GetPurchaseRequisitionsQuery : IQuery<IReadOnlyList<PurchaseRequisitionDto>>;

public sealed class GetPurchaseRequisitionsHandler(IProcurementDbContext db)
    : IRequestHandler<GetPurchaseRequisitionsQuery, Result<IReadOnlyList<PurchaseRequisitionDto>>>
{
    public async Task<Result<IReadOnlyList<PurchaseRequisitionDto>>> Handle(GetPurchaseRequisitionsQuery request, CancellationToken ct)
    {
        var items = await db.PurchaseRequisitions.AsNoTracking()
            .Include(x => x.Lines)
            .OrderByDescending(x => x.NeededByDate)
            .Take(100)
            .ToListAsync(ct);

        return items.Select(CreatePurchaseRequisitionHandler.ToDto).ToList();
    }
}
