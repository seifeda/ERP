using ERP.Modules.Finance.Domain.Invoices;
using Shouldly;
using Xunit;

namespace ERP.Modules.Finance.Tests;

public sealed class InvoiceDomainTests
{
    private static readonly Guid TenantId = Guid.CreateVersion7();

    [Fact]
    public void ApplyPayment_PartialAndFull_UpdatesStatusAndBalance()
    {
        var invoice = Invoice.Create(
            TenantId,
            "AR-202612-0001",
            InvoiceType.Receivable,
            "Acme Corp",
            new DateOnly(2026, 12, 1),
            new DateOnly(2026, 12, 31),
            1000m).Value;

        invoice.Issue().IsSuccess.ShouldBeTrue();
        invoice.Status.ShouldBe(InvoiceStatus.Issued);

        invoice.ApplyPayment(400m).IsSuccess.ShouldBeTrue();
        invoice.Status.ShouldBe(InvoiceStatus.PartiallyPaid);
        invoice.BalanceDue.ShouldBe(600m);

        invoice.ApplyPayment(600m).IsSuccess.ShouldBeTrue();
        invoice.Status.ShouldBe(InvoiceStatus.Paid);
        invoice.BalanceDue.ShouldBe(0m);
    }

    [Fact]
    public void ApplyPayment_ExceedingBalance_ReturnsValidationFailure()
    {
        var invoice = Invoice.Create(
            TenantId,
            "AP-202612-0001",
            InvoiceType.Payable,
            "Supplier Ltd",
            new DateOnly(2026, 12, 1),
            new DateOnly(2026, 12, 31),
            200m).Value;
        invoice.Issue();

        var result = invoice.ApplyPayment(250m);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("finance.payment.exceeds_balance");
    }
}
