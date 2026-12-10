using ERP.Modules.Sales.Application.Abstractions;
using ERP.Modules.Sales.Domain.Crm;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Sales.Application.Crm;

public sealed record SalesContactDto(Guid Id, Guid? CustomerId, string FullName, string? JobTitle, string? Email, string? Phone);
public sealed record CreateSalesContactCommand(string FullName, Guid? CustomerId, string? JobTitle, string? Email, string? Phone) : ICommand<SalesContactDto>;
public sealed class CreateSalesContactValidator : AbstractValidator<CreateSalesContactCommand>
{
    public CreateSalesContactValidator() { RuleFor(x => x.FullName).NotEmpty().MaximumLength(200); RuleFor(x => x.JobTitle).MaximumLength(120); RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email)); RuleFor(x => x.Phone).MaximumLength(40); }
}
public sealed class CreateSalesContactHandler(ISalesDbContext db, ITenantContext tenant) : IRequestHandler<CreateSalesContactCommand, Result<SalesContactDto>>
{
    public async Task<Result<SalesContactDto>> Handle(CreateSalesContactCommand request, CancellationToken ct)
    {
        if (request.CustomerId is Guid customerId && !await db.Customers.AnyAsync(x => x.Id == customerId, ct)) return Error.NotFound("sales.customer.not_found", "Customer was not found.");
        var result = SalesContact.Create(tenant.TenantId, request.FullName, request.CustomerId, request.JobTitle, request.Email, request.Phone);
        if (result.IsFailure) return result.Error;
        db.SalesContacts.Add(result.Value); await db.SaveChangesAsync(ct);
        var x = result.Value; return new SalesContactDto(x.Id, x.CustomerId, x.FullName, x.JobTitle, x.Email, x.Phone);
    }
}
public sealed record GetSalesContactsQuery : IQuery<IReadOnlyList<SalesContactDto>>;
public sealed class GetSalesContactsHandler(ISalesDbContext db) : IRequestHandler<GetSalesContactsQuery, Result<IReadOnlyList<SalesContactDto>>>
{
    public async Task<Result<IReadOnlyList<SalesContactDto>>> Handle(GetSalesContactsQuery request, CancellationToken ct) => await db.SalesContacts.AsNoTracking().OrderBy(x => x.FullName).Select(x => new SalesContactDto(x.Id, x.CustomerId, x.FullName, x.JobTitle, x.Email, x.Phone)).ToListAsync(ct);
}

public sealed record SalesOpportunityDto(Guid Id, string Name, Guid? CustomerId, Guid? ContactId, decimal Amount, int ProbabilityPercent, decimal WeightedAmount, DateOnly ExpectedCloseDate, OpportunityStage Stage, string? LossReason);
public sealed record CreateSalesOpportunityCommand(string Name, Guid? CustomerId, Guid? ContactId, decimal Amount, int ProbabilityPercent, DateOnly ExpectedCloseDate) : ICommand<SalesOpportunityDto>;
public sealed class CreateSalesOpportunityValidator : AbstractValidator<CreateSalesOpportunityCommand>
{
    public CreateSalesOpportunityValidator() { RuleFor(x => x.Name).NotEmpty().MaximumLength(200); RuleFor(x => x.Amount).GreaterThan(0); RuleFor(x => x.ProbabilityPercent).InclusiveBetween(0, 100); }
}
public sealed class CreateSalesOpportunityHandler(ISalesDbContext db, ITenantContext tenant) : IRequestHandler<CreateSalesOpportunityCommand, Result<SalesOpportunityDto>>
{
    public async Task<Result<SalesOpportunityDto>> Handle(CreateSalesOpportunityCommand request, CancellationToken ct)
    {
        if (request.CustomerId is Guid customerId && !await db.Customers.AnyAsync(x => x.Id == customerId, ct)) return Error.NotFound("sales.customer.not_found", "Customer was not found.");
        if (request.ContactId is Guid contactId && !await db.SalesContacts.AnyAsync(x => x.Id == contactId && (request.CustomerId == null || x.CustomerId == request.CustomerId), ct)) return Error.NotFound("sales.contact.not_found", "Contact was not found for the selected customer.");
        var result = SalesOpportunity.Create(tenant.TenantId, request.Name, request.CustomerId, request.ContactId, request.Amount, request.ProbabilityPercent, request.ExpectedCloseDate);
        if (result.IsFailure) return result.Error;
        db.SalesOpportunities.Add(result.Value); await db.SaveChangesAsync(ct); return ToDto(result.Value);
    }
    internal static SalesOpportunityDto ToDto(SalesOpportunity x) => new(x.Id, x.Name, x.CustomerId, x.ContactId, x.Amount, x.ProbabilityPercent, decimal.Round(x.Amount * x.ProbabilityPercent / 100m, 2), x.ExpectedCloseDate, x.Stage, x.LossReason);
}
public sealed record MoveSalesOpportunityCommand(Guid Id, OpportunityStage Stage, string? LossReason = null) : ICommand;
public sealed class MoveSalesOpportunityHandler(ISalesDbContext db) : IRequestHandler<MoveSalesOpportunityCommand, Result>
{
    public async Task<Result> Handle(MoveSalesOpportunityCommand request, CancellationToken ct)
    {
        var entity = await db.SalesOpportunities.FirstOrDefaultAsync(x => x.Id == request.Id, ct);
        if (entity is null) return Error.NotFound("sales.opportunity.not_found", "Opportunity was not found.");
        var result = entity.MoveTo(request.Stage, request.LossReason); if (result.IsFailure) return result;
        await db.SaveChangesAsync(ct); return Result.Success();
    }
}
public sealed record GetSalesOpportunitiesQuery : IQuery<IReadOnlyList<SalesOpportunityDto>>;
public sealed class GetSalesOpportunitiesHandler(ISalesDbContext db) : IRequestHandler<GetSalesOpportunitiesQuery, Result<IReadOnlyList<SalesOpportunityDto>>>
{
    public async Task<Result<IReadOnlyList<SalesOpportunityDto>>> Handle(GetSalesOpportunitiesQuery request, CancellationToken ct) => (await db.SalesOpportunities.AsNoTracking().OrderBy(x => x.ExpectedCloseDate).ThenBy(x => x.Name).ToListAsync(ct)).Select(CreateSalesOpportunityHandler.ToDto).ToList();
}
