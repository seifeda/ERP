using ERP.Modules.Procurement.Application.Abstractions;
using ERP.Modules.Procurement.Domain.Vendors;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Procurement.Application.Vendors;

public sealed record VendorDto(Guid Id, string Code, string Name, string? TaxId, string? Email, int Rating, bool IsActive);

public sealed record CreateVendorCommand(string Code, string Name, string? TaxId = null, string? Email = null) : ICommand<VendorDto>;

public sealed class CreateVendorValidator : AbstractValidator<CreateVendorCommand>
{
    public CreateVendorValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(32);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
    }
}

public sealed class CreateVendorHandler(
    IProcurementDbContext db,
    ITenantContext tenantContext) : IRequestHandler<CreateVendorCommand, Result<VendorDto>>
{
    public async Task<Result<VendorDto>> Handle(CreateVendorCommand request, CancellationToken ct)
    {
        var code = request.Code.Trim().ToUpperInvariant();
        if (await db.Vendors.AnyAsync(v => v.Code == code, ct))
        {
            return Error.Conflict("procurement.vendor.duplicate", $"Vendor '{code}' already exists.");
        }

        var created = Vendor.Create(tenantContext.TenantId, code, request.Name, request.TaxId, request.Email);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var v = created.Value;
        db.Vendors.Add(v);
        await db.SaveChangesAsync(ct);

        return new VendorDto(v.Id, v.Code, v.Name, v.TaxId, v.Email, v.Rating, v.IsActive);
    }
}

public sealed record GetVendorsQuery : IQuery<IReadOnlyList<VendorDto>>;

public sealed class GetVendorsHandler(IProcurementDbContext db)
    : IRequestHandler<GetVendorsQuery, Result<IReadOnlyList<VendorDto>>>
{
    public async Task<Result<IReadOnlyList<VendorDto>>> Handle(GetVendorsQuery request, CancellationToken ct)
    {
        return await db.Vendors
            .AsNoTracking()
            .OrderBy(v => v.Code)
            .Select(v => new VendorDto(v.Id, v.Code, v.Name, v.TaxId, v.Email, v.Rating, v.IsActive))
            .ToListAsync(ct);
    }
}
