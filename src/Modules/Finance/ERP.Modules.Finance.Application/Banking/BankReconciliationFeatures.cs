using ERP.Modules.Finance.Application.Abstractions;
using ERP.Modules.Finance.Application.Invoices;
using ERP.Modules.Finance.Domain.Banking;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Finance.Application.Banking;

public sealed record BankStatementLineDto(
    Guid Id,
    string BankAccountCode,
    DateOnly StatementDate,
    string Description,
    string? Reference,
    decimal Amount,
    string Currency,
    bool IsReconciled,
    Guid? MatchedPaymentId,
    DateTimeOffset? ReconciledAt);

public sealed record BankReconciliationBoardDto(
    IReadOnlyList<BankStatementLineDto> StatementLines,
    IReadOnlyList<PaymentDto> UnreconciledPayments,
    decimal TotalStatementAmount,
    decimal ReconciledAmount);

public sealed record AddBankStatementLineCommand(
    string BankAccountCode,
    DateOnly StatementDate,
    string Description,
    decimal Amount,
    string Currency = "USD",
    string? Reference = null) : ICommand<BankStatementLineDto>;

public sealed class AddBankStatementLineValidator : AbstractValidator<AddBankStatementLineCommand>
{
    public AddBankStatementLineValidator()
    {
        RuleFor(x => x.BankAccountCode).NotEmpty().MaximumLength(32);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(250);
        RuleFor(x => x.Amount).NotEqual(0m);
        RuleFor(x => x.Currency).NotEmpty().Length(3);
    }
}

public sealed class AddBankStatementLineHandler(
    IFinanceDbContext db,
    ITenantContext tenantContext) : IRequestHandler<AddBankStatementLineCommand, Result<BankStatementLineDto>>
{
    public async Task<Result<BankStatementLineDto>> Handle(AddBankStatementLineCommand request, CancellationToken ct)
    {
        var created = BankStatementLine.Create(
            tenantContext.TenantId,
            request.BankAccountCode,
            request.StatementDate,
            request.Description,
            request.Amount,
            request.Currency,
            request.Reference);

        if (created.IsFailure)
        {
            return created.Error;
        }

        var line = created.Value;
        db.BankStatementLines.Add(line);
        await db.SaveChangesAsync(ct);

        return new BankStatementLineDto(
            line.Id, line.BankAccountCode, line.StatementDate, line.Description,
            line.Reference, line.Amount, line.Currency, line.IsReconciled,
            line.MatchedPaymentId, line.ReconciledAt);
    }
}

public sealed record ReconcilePaymentCommand(Guid StatementLineId, Guid PaymentId) : ICommand;

public sealed class ReconcilePaymentHandler(
    IFinanceDbContext db,
    IDateTimeProvider clock) : IRequestHandler<ReconcilePaymentCommand, Result>
{
    public async Task<Result> Handle(ReconcilePaymentCommand request, CancellationToken ct)
    {
        var line = await db.BankStatementLines.FirstOrDefaultAsync(x => x.Id == request.StatementLineId, ct);
        if (line is null)
        {
            return Error.NotFound("finance.bank.line_not_found", "Bank statement line was not found.");
        }

        var payment = await db.Payments.FirstOrDefaultAsync(p => p.Id == request.PaymentId, ct);
        if (payment is null)
        {
            return Error.NotFound("finance.payment.not_found", "Payment was not found.");
        }

        var alreadyMatched = await db.BankStatementLines.AnyAsync(x => x.MatchedPaymentId == payment.Id, ct);
        if (alreadyMatched)
        {
            return Error.Conflict("finance.bank.payment_already_matched", "This payment is already matched to another statement line.");
        }

        var res = line.ReconcileWith(payment.Id, clock.UtcNow);
        if (res.IsFailure)
        {
            return res;
        }

        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record GetBankReconciliationBoardQuery : IQuery<BankReconciliationBoardDto>;

public sealed class GetBankReconciliationBoardHandler(IFinanceDbContext db)
    : IRequestHandler<GetBankReconciliationBoardQuery, Result<BankReconciliationBoardDto>>
{
    public async Task<Result<BankReconciliationBoardDto>> Handle(GetBankReconciliationBoardQuery request, CancellationToken ct)
    {
        var lines = await db.BankStatementLines
            .AsNoTracking()
            .OrderByDescending(x => x.StatementDate)
            .Take(100)
            .Select(x => new BankStatementLineDto(
                x.Id, x.BankAccountCode, x.StatementDate, x.Description,
                x.Reference, x.Amount, x.Currency, x.IsReconciled,
                x.MatchedPaymentId, x.ReconciledAt))
            .ToListAsync(ct);

        var matchedIds = lines.Where(l => l.MatchedPaymentId.HasValue).Select(l => l.MatchedPaymentId!.Value).ToHashSet();

        var payments = await db.Payments
            .AsNoTracking()
            .OrderByDescending(p => p.PaidAt)
            .Take(100)
            .ToListAsync(ct);

        var unreconciled = payments
            .Where(p => !matchedIds.Contains(p.Id))
            .Select(p => new PaymentDto(p.Id, p.PaymentNumber, p.InvoiceId, p.Amount, p.Currency, p.Method, p.PaidAt, p.Reference))
            .ToList();

        return new BankReconciliationBoardDto(
            lines,
            unreconciled,
            lines.Sum(l => Math.Abs(l.Amount)),
            lines.Where(l => l.IsReconciled).Sum(l => Math.Abs(l.Amount)));
    }
}
