using ERP.Modules.Finance.Application.Abstractions;
using ERP.Modules.Finance.Application.Invoices;
using ERP.Modules.Finance.Domain.Banking;
using ERP.Modules.Finance.Domain.Invoices;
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
    IReadOnlyList<BankPaymentMatchSuggestionDto> MatchSuggestions,
    decimal TotalStatementAmount,
    decimal ReconciledAmount);

public sealed record BankPaymentMatchSuggestionDto(Guid StatementLineId, Guid PaymentId, string PaymentNumber, decimal Amount, string Currency, int Score, string Reason);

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

public sealed record BankStatementImportRow(string BankAccountCode, DateOnly StatementDate, string Description, decimal Amount, string Currency = "USD", string? Reference = null);
public sealed record ImportBankStatementCommand(IReadOnlyList<BankStatementImportRow> Rows) : ICommand<BankStatementImportResultDto>;
public sealed record BankStatementImportResultDto(int ImportedCount, int DuplicateCount, int InvalidCount, IReadOnlyList<string> Errors);

public sealed class ImportBankStatementValidator : AbstractValidator<ImportBankStatementCommand>
{
    public ImportBankStatementValidator()
    {
        RuleFor(x => x.Rows).NotNull().NotEmpty().Must(rows => rows.Count <= 10000)
            .WithMessage("A statement import can contain at most 10,000 rows.");
        RuleForEach(x => x.Rows).ChildRules(row =>
        {
            row.RuleFor(x => x.BankAccountCode).NotEmpty().MaximumLength(32);
            row.RuleFor(x => x.Description).NotEmpty().MaximumLength(250);
            row.RuleFor(x => x.Amount).NotEqual(0m);
            row.RuleFor(x => x.Currency).NotEmpty().Length(3);
            row.RuleFor(x => x.Reference).MaximumLength(120);
        });
    }
}

public sealed class ImportBankStatementHandler(IFinanceDbContext db, ITenantContext tenantContext)
    : IRequestHandler<ImportBankStatementCommand, Result<BankStatementImportResultDto>>
{
    public async Task<Result<BankStatementImportResultDto>> Handle(ImportBankStatementCommand request, CancellationToken ct)
    {
        if (request.Rows.Count == 0) return Error.Validation("finance.bank.import_empty", "The statement contains no transaction rows.");
        var minDate = request.Rows.Min(x => x.StatementDate);
        var maxDate = request.Rows.Max(x => x.StatementDate);
        var accountCodes = request.Rows.Select(x => x.BankAccountCode.Trim().ToUpperInvariant()).Distinct().ToArray();
        var existing = await db.BankStatementLines.AsNoTracking()
            .Where(x => accountCodes.Contains(x.BankAccountCode) && x.StatementDate >= minDate && x.StatementDate <= maxDate)
            .Select(x => new BankStatementImportRow(x.BankAccountCode, x.StatementDate, x.Description, x.Amount, x.Currency, x.Reference))
            .ToListAsync(ct);

        var seen = existing.Select(Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var imported = 0;
        var duplicates = 0;
        var invalid = 0;
        var errors = new List<string>();
        for (var i = 0; i < request.Rows.Count; i++)
        {
            var row = request.Rows[i];
            var key = Key(row);
            if (!seen.Add(key)) { duplicates++; continue; }

            var created = BankStatementLine.Create(tenantContext.TenantId, row.BankAccountCode, row.StatementDate, row.Description, row.Amount, row.Currency, row.Reference);
            if (created.IsFailure)
            {
                invalid++;
                if (errors.Count < 20) errors.Add($"Row {i + 1}: {created.Error.Message}");
                continue;
            }
            db.BankStatementLines.Add(created.Value);
            imported++;
        }

        if (imported > 0) await db.SaveChangesAsync(ct);
        return new BankStatementImportResultDto(imported, duplicates, invalid, errors);
    }

    private static string Key(BankStatementImportRow row) =>
        $"{row.BankAccountCode.Trim().ToUpperInvariant()}|{row.StatementDate:yyyy-MM-dd}|{row.Description.Trim().ToUpperInvariant()}|{decimal.Round(row.Amount, 4)}|{row.Currency.Trim().ToUpperInvariant()}|{row.Reference?.Trim().ToUpperInvariant()}";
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

        var invoice = await db.Invoices.AsNoTracking().FirstOrDefaultAsync(x => x.Id == payment.InvoiceId, ct);
        if (invoice is null)
        {
            return Error.NotFound("finance.invoice.not_found", "The payment's invoice was not found.");
        }

        if (!string.Equals(line.Currency, payment.Currency, StringComparison.OrdinalIgnoreCase)
            || decimal.Round(Math.Abs(line.Amount), 4) != decimal.Round(payment.Amount, 4)
            || (invoice.Type == InvoiceType.Receivable && line.Amount < 0)
            || (invoice.Type == InvoiceType.Payable && line.Amount > 0))
        {
            return Error.Conflict("finance.bank.payment_mismatch", "Statement line and payment must have matching amount, currency and bank direction.");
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

        var matchedIds = await db.BankStatementLines.AsNoTracking().Where(x => x.MatchedPaymentId.HasValue)
            .Select(x => x.MatchedPaymentId!.Value).ToListAsync(ct);

        var payments = await db.Payments
            .AsNoTracking()
            .OrderByDescending(p => p.PaidAt)
            .Take(500)
            .ToListAsync(ct);

        var invoiceIds = payments.Select(x => x.InvoiceId).Distinct().ToArray();
        var invoiceTypes = await db.Invoices.AsNoTracking().Where(x => invoiceIds.Contains(x.Id))
            .Select(x => new { x.Id, x.Type }).ToDictionaryAsync(x => x.Id, x => x.Type, ct);

        var unreconciled = payments
            .Where(p => !matchedIds.Contains(p.Id))
            .Select(p => new PaymentDto(p.Id, p.PaymentNumber, p.InvoiceId, p.Amount, p.Currency, p.Method, p.PaidAt, p.Reference))
            .ToList();

        var suggestions = lines.Where(x => !x.IsReconciled)
            .SelectMany(line => payments
                .Where(payment => !matchedIds.Contains(payment.Id)
                    && payment.Currency.Equals(line.Currency, StringComparison.OrdinalIgnoreCase)
                    && decimal.Round(payment.Amount, 4) == decimal.Round(Math.Abs(line.Amount), 4)
                    && invoiceTypes.TryGetValue(payment.InvoiceId, out var invoiceType)
                    && (invoiceType == InvoiceType.Receivable ? line.Amount > 0 : line.Amount < 0)
                    && Math.Abs(DateOnly.FromDateTime(payment.PaidAt.UtcDateTime).DayNumber - line.StatementDate.DayNumber) <= 7)
                .Select(payment =>
                {
                    var dayDifference = Math.Abs(DateOnly.FromDateTime(payment.PaidAt.UtcDateTime).DayNumber - line.StatementDate.DayNumber);
                    var referenceMatch = !string.IsNullOrWhiteSpace(line.Reference)
                        && string.Equals(line.Reference.Trim(), payment.Reference?.Trim(), StringComparison.OrdinalIgnoreCase);
                    var score = referenceMatch ? 100 : dayDifference == 0 ? 90 : dayDifference <= 2 ? 75 : 60;
                    var reason = referenceMatch ? "Amount, date and reference match" : dayDifference == 0 ? "Amount and same date" : $"Amount and {dayDifference} day(s) apart";
                    return new BankPaymentMatchSuggestionDto(line.Id, payment.Id, payment.PaymentNumber, payment.Amount, payment.Currency, score, reason);
                })
                .OrderByDescending(candidate => candidate.Score)
                .ThenBy(candidate => candidate.PaymentNumber)
                .Take(3))
            .ToList();

        return new BankReconciliationBoardDto(
            lines,
            unreconciled,
            suggestions,
            lines.Sum(l => Math.Abs(l.Amount)),
            lines.Where(l => l.IsReconciled).Sum(l => Math.Abs(l.Amount)));
    }
}
