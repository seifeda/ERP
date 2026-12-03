using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Sales.Domain.Customers;

public sealed class Customer : AggregateRoot, IAuditable
{
    private Customer()
    {
    }

    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public decimal CreditLimit { get; private set; }
    public decimal CurrentExposure { get; private set; }
    public string PaymentTerms { get; private set; } = "NET30";
    public bool IsActive { get; private set; } = true;

    public static Result<Customer> Create(
        Guid tenantId,
        string code,
        string name,
        decimal creditLimit = 10000m,
        string paymentTerms = "NET30")
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return Error.Validation("sales.customer.code_required", "Customer code is required.");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return Error.Validation("sales.customer.name_required", "Customer name is required.");
        }

        if (creditLimit < 0m)
        {
            return Error.Validation("sales.customer.credit_negative", "Credit limit cannot be negative.");
        }

        var c = new Customer
        {
            Code = code.Trim().ToUpperInvariant(),
            Name = name.Trim(),
            CreditLimit = decimal.Round(creditLimit, 4, MidpointRounding.AwayFromZero),
            PaymentTerms = string.IsNullOrWhiteSpace(paymentTerms) ? "NET30" : paymentTerms.Trim().ToUpperInvariant(),
            IsActive = true
        };
        c.AssignTenant(tenantId);
        return c;
    }

    public Result CheckAndAddExposure(decimal orderAmount)
    {
        if (CreditLimit > 0m && CurrentExposure + orderAmount > CreditLimit)
        {
            return Error.Conflict(
                "sales.customer.credit_limit_exceeded",
                $"Order amount ({orderAmount:N2}) exceeds remaining credit limit ({CreditLimit - CurrentExposure:N2}).");
        }

        CurrentExposure += decimal.Round(orderAmount, 4, MidpointRounding.AwayFromZero);
        return Result.Success();
    }
}
