using ERP.Modules.Sales.Application.Abstractions;
using ERP.Modules.Sales.Domain.Customers;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Sales.Application.Customers;

public sealed record CustomerDto(
    Guid Id,
    string Code,
    string Name,
    decimal CreditLimit,
    decimal CurrentExposure,
    string PaymentTerms,
    bool IsActive);

public sealed record CreateCustomerCommand(
    string Code,
    string Name,
    decimal CreditLimit = 10000m,
    string PaymentTerms = "NET30") : ICommand<CustomerDto>;

public sealed class CreateCustomerValidator : AbstractValidator<CreateCustomerCommand>
{
    public CreateCustomerValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(32);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.CreditLimit).GreaterThanOrEqualTo(0);
    }
}

public sealed class CreateCustomerHandler(
    ISalesDbContext db,
    ITenantContext tenantContext) : IRequestHandler<CreateCustomerCommand, Result<CustomerDto>>
{
    public async Task<Result<CustomerDto>> Handle(CreateCustomerCommand request, CancellationToken ct)
    {
        var code = request.Code.Trim().ToUpperInvariant();
        if (await db.Customers.AnyAsync(c => c.Code == code, ct))
        {
            return Error.Conflict("sales.customer.duplicate", $"Customer '{code}' already exists.");
        }

        var created = Customer.Create(tenantContext.TenantId, code, request.Name, request.CreditLimit, request.PaymentTerms);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var c = created.Value;
        db.Customers.Add(c);
        await db.SaveChangesAsync(ct);

        return new CustomerDto(c.Id, c.Code, c.Name, c.CreditLimit, c.CurrentExposure, c.PaymentTerms, c.IsActive);
    }
}

public sealed record GetCustomersQuery : IQuery<IReadOnlyList<CustomerDto>>;

public sealed class GetCustomersHandler(ISalesDbContext db)
    : IRequestHandler<GetCustomersQuery, Result<IReadOnlyList<CustomerDto>>>
{
    public async Task<Result<IReadOnlyList<CustomerDto>>> Handle(GetCustomersQuery request, CancellationToken ct)
    {
        return await db.Customers
            .AsNoTracking()
            .OrderBy(c => c.Code)
            .Select(c => new CustomerDto(c.Id, c.Code, c.Name, c.CreditLimit, c.CurrentExposure, c.PaymentTerms, c.IsActive))
            .ToListAsync(ct);
    }
}
