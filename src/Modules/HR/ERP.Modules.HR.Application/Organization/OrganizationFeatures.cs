using ERP.Modules.HR.Application.Abstractions;
using ERP.Modules.HR.Domain.People;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using HrOrganization = ERP.Modules.HR.Domain.People.Organization;

namespace ERP.Modules.HR.Application.Organization;

public sealed record OrganizationDto(Guid Id, string Code, string Name, string CurrencyCode, bool IsActive);
public sealed record OrganizationUnitDto(Guid Id, Guid OrganizationId, Guid? ParentUnitId, string Code, string Name,
    OrganizationUnitType Type, DateOnly EffectiveFrom, DateOnly? EffectiveTo, bool IsActive);
public sealed record OrganizationStructureDto(IReadOnlyList<OrganizationDto> Organizations,
    IReadOnlyList<OrganizationUnitDto> Units, IReadOnlyList<OrganizationStructureChangeDto> Changes,
    IReadOnlyList<JobGradeDto> Grades, IReadOnlyList<PositionDto> Positions);
public sealed record OrganizationStructureChangeDto(Guid UnitId, string PreviousName, string NewName,
    Guid? PreviousParentUnitId, Guid? NewParentUnitId, DateOnly EffectiveDate, string Reason);
public sealed record JobGradeDto(Guid Id, string Code, string Name, decimal MinimumSalary, decimal MaximumSalary,
    string CurrencyCode, bool IsActive);
public sealed record PositionDto(Guid Id, Guid OrganizationId, Guid OrganizationUnitId, Guid? JobGradeId,
    Guid? ReportsToPositionId, string Code, string Title, int ApprovedHeadcount, int OccupiedHeadcount,
    DateOnly EffectiveFrom, DateOnly? EffectiveTo, bool IsActive, string Requirements, string Responsibilities);

public sealed record GetOrganizationStructureQuery(Guid? OrganizationId = null) : IQuery<OrganizationStructureDto>;
public sealed class GetOrganizationStructureHandler(IHrDbContext db)
    : IRequestHandler<GetOrganizationStructureQuery, Result<OrganizationStructureDto>>
{
    public async Task<Result<OrganizationStructureDto>> Handle(GetOrganizationStructureQuery request, CancellationToken ct)
    {
        var orgs = db.Organizations.AsNoTracking(); var units = db.OrganizationUnits.AsNoTracking();
        var grades = db.JobGrades.AsNoTracking(); var positions = db.Positions.AsNoTracking();
        if (request.OrganizationId is { } id)
        {
            orgs = orgs.Where(x => x.Id == id); units = units.Where(x => x.OrganizationId == id);
            positions = positions.Where(x => x.OrganizationId == id);
        }
        var result = new OrganizationStructureDto(
            await orgs.OrderBy(x => x.Code).Select(x => new OrganizationDto(x.Id, x.Code, x.Name, x.CurrencyCode, x.IsActive)).ToListAsync(ct),
            await units.OrderBy(x => x.Code).Select(x => new OrganizationUnitDto(x.Id, x.OrganizationId, x.ParentUnitId,
                x.Code, x.Name, x.Type, x.EffectiveFrom, x.EffectiveTo, x.IsActive)).ToListAsync(ct),
            await db.OrganizationStructureChanges.AsNoTracking().Where(x => request.OrganizationId == null || x.OrganizationId == request.OrganizationId)
                .OrderByDescending(x => x.EffectiveDate).Take(200).Select(x => new OrganizationStructureChangeDto(x.UnitId,
                    x.PreviousName, x.NewName, x.PreviousParentUnitId, x.NewParentUnitId, x.EffectiveDate, x.Reason)).ToListAsync(ct),
            await grades.OrderBy(x => x.Code).Select(x => new JobGradeDto(x.Id, x.Code, x.Name, x.MinimumSalary, x.MaximumSalary, x.CurrencyCode, x.IsActive)).ToListAsync(ct),
            await positions.OrderBy(x => x.Code).Select(x => new PositionDto(x.Id, x.OrganizationId, x.OrganizationUnitId,
                x.JobGradeId, x.ReportsToPositionId, x.Code, x.Title, x.ApprovedHeadcount, x.OccupiedHeadcount,
                x.EffectiveFrom, x.EffectiveTo, x.IsActive, x.Requirements, x.Responsibilities)).ToListAsync(ct));
        return result;
    }
}

public sealed record CreateOrganizationCommand(string Code, string Name, string CurrencyCode = "ETB") : ICommand<OrganizationDto>;
public sealed class CreateOrganizationValidator : AbstractValidator<CreateOrganizationCommand>
{
    public CreateOrganizationValidator() { RuleFor(x => x.Code).NotEmpty().MaximumLength(32); RuleFor(x => x.Name).NotEmpty().MaximumLength(200); RuleFor(x => x.CurrencyCode).Length(3); }
}
public sealed class CreateOrganizationHandler(IHrDbContext db, ITenantContext tenant)
    : IRequestHandler<CreateOrganizationCommand, Result<OrganizationDto>>
{
    public async Task<Result<OrganizationDto>> Handle(CreateOrganizationCommand r, CancellationToken ct)
    {
        var code = r.Code.Trim().ToUpperInvariant();
        if (await db.Organizations.AnyAsync(x => x.Code == code, ct)) return Error.Conflict("hr.organization.duplicate", $"Organization '{code}' already exists.");
        var result = HrOrganization.Create(tenant.TenantId, code, r.Name, r.CurrencyCode);
        if (result.IsFailure) return result.Error;
        db.Organizations.Add(result.Value); await db.SaveChangesAsync(ct);
        var x = result.Value; return new OrganizationDto(x.Id, x.Code, x.Name, x.CurrencyCode, x.IsActive);
    }
}

public sealed record CreateOrganizationUnitCommand(Guid OrganizationId, Guid? ParentUnitId, string Code, string Name,
    OrganizationUnitType Type, DateOnly EffectiveFrom, DateOnly? EffectiveTo = null) : ICommand<OrganizationUnitDto>;
public sealed class CreateOrganizationUnitValidator : AbstractValidator<CreateOrganizationUnitCommand>
{
    public CreateOrganizationUnitValidator() { RuleFor(x => x.OrganizationId).NotEmpty(); RuleFor(x => x.Code).NotEmpty().MaximumLength(32);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150); RuleFor(x => x.Type).IsInEnum(); RuleFor(x => x.EffectiveFrom).NotEmpty();
        RuleFor(x => x.EffectiveTo).Must((command, end) => !end.HasValue || end.Value >= command.EffectiveFrom)
            .WithMessage("Effective end date must be on or after the start date."); }
}
public sealed class CreateOrganizationUnitHandler(IHrDbContext db, ITenantContext tenant)
    : IRequestHandler<CreateOrganizationUnitCommand, Result<OrganizationUnitDto>>
{
    public async Task<Result<OrganizationUnitDto>> Handle(CreateOrganizationUnitCommand r, CancellationToken ct)
    {
        if (!await db.Organizations.AnyAsync(x => x.Id == r.OrganizationId && x.IsActive, ct)) return Error.NotFound("hr.organization.not_found", "Active organization not found.");
        if (r.ParentUnitId.HasValue && !await db.OrganizationUnits.AnyAsync(x => x.Id == r.ParentUnitId && x.OrganizationId == r.OrganizationId, ct))
            return Error.Validation("hr.org_unit.parent_invalid", "Parent unit must belong to the selected organization.");
        var code = r.Code.Trim().ToUpperInvariant();
        if (await db.OrganizationUnits.AnyAsync(x => x.OrganizationId == r.OrganizationId && x.Code == code, ct)) return Error.Conflict("hr.org_unit.duplicate", $"Unit '{code}' already exists in this organization.");
        var result = OrganizationUnit.Create(tenant.TenantId, r.OrganizationId, r.ParentUnitId, code, r.Name, r.Type, r.EffectiveFrom, r.EffectiveTo);
        if (result.IsFailure) return result.Error;
        var x = result.Value; db.OrganizationUnits.Add(x); await db.SaveChangesAsync(ct);
        return new OrganizationUnitDto(x.Id, x.OrganizationId, x.ParentUnitId, x.Code, x.Name, x.Type, x.EffectiveFrom, x.EffectiveTo, x.IsActive);
    }
}

public sealed record RestructureOrganizationUnitCommand(Guid UnitId, Guid? ParentUnitId, string Name,
    OrganizationUnitType Type, DateOnly EffectiveDate, DateOnly? EffectiveTo, string Reason) : ICommand<OrganizationUnitDto>;
public sealed class RestructureOrganizationUnitHandler(IHrDbContext db)
    : IRequestHandler<RestructureOrganizationUnitCommand, Result<OrganizationUnitDto>>
{
    public async Task<Result<OrganizationUnitDto>> Handle(RestructureOrganizationUnitCommand r, CancellationToken ct)
    {
        var unit = await db.OrganizationUnits.FirstOrDefaultAsync(x => x.Id == r.UnitId, ct);
        if (unit is null) return Error.NotFound("hr.org_unit.not_found", "Organization unit not found.");
        var newParent = r.ParentUnitId;
        if (newParent.HasValue)
        {
            var parent = await db.OrganizationUnits.FirstOrDefaultAsync(x => x.Id == newParent && x.OrganizationId == unit.OrganizationId, ct);
            if (parent is null) return Error.Validation("hr.org_unit.parent_invalid", "Parent unit must belong to the same organization.");
            var ancestors = new HashSet<Guid> { unit.Id }; var cursor = parent;
            while (cursor is not null)
            {
                if (!ancestors.Add(cursor.Id)) return Error.Validation("hr.org_unit.cycle", "The new parent would create a hierarchy cycle.");
                cursor = cursor.ParentUnitId is { } parentId ? await db.OrganizationUnits.FirstOrDefaultAsync(x => x.Id == parentId, ct) : null;
            }
        }
        var oldParent = unit.ParentUnitId; var oldName = unit.Name;
        var result = unit.Restructure(newParent, r.Name, r.Type, r.EffectiveDate, r.EffectiveTo);
        if (result.IsFailure) return result.Error;
        db.OrganizationStructureChanges.Add(OrganizationStructureChange.Record(unit.TenantId, unit.OrganizationId,
            unit.Id, oldParent, newParent, oldName, unit.Name, r.EffectiveDate, r.Reason));
        await db.SaveChangesAsync(ct);
        return new OrganizationUnitDto(unit.Id, unit.OrganizationId, unit.ParentUnitId, unit.Code, unit.Name, unit.Type, unit.EffectiveFrom, unit.EffectiveTo, unit.IsActive);
    }
}

public sealed record CreateJobGradeCommand(string Code, string Name, decimal MinimumSalary, decimal MaximumSalary,
    string CurrencyCode = "ETB") : ICommand<JobGradeDto>;
public sealed class CreateJobGradeValidator : AbstractValidator<CreateJobGradeCommand>
{
    public CreateJobGradeValidator() { RuleFor(x => x.Code).NotEmpty().MaximumLength(32); RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.MinimumSalary).GreaterThanOrEqualTo(0); RuleFor(x => x.MaximumSalary).GreaterThanOrEqualTo(x => x.MinimumSalary);
        RuleFor(x => x.CurrencyCode).Length(3); }
}
public sealed class CreateJobGradeHandler(IHrDbContext db, ITenantContext tenant)
    : IRequestHandler<CreateJobGradeCommand, Result<JobGradeDto>>
{
    public async Task<Result<JobGradeDto>> Handle(CreateJobGradeCommand r, CancellationToken ct)
    {
        var code = r.Code.Trim().ToUpperInvariant();
        if (await db.JobGrades.AnyAsync(x => x.Code == code, ct)) return Error.Conflict("hr.grade.duplicate", $"Job grade '{code}' already exists.");
        var result = JobGrade.Create(tenant.TenantId, code, r.Name, r.MinimumSalary, r.MaximumSalary, r.CurrencyCode);
        if (result.IsFailure) return result.Error;
        var x = result.Value; db.JobGrades.Add(x); await db.SaveChangesAsync(ct);
        return new JobGradeDto(x.Id, x.Code, x.Name, x.MinimumSalary, x.MaximumSalary, x.CurrencyCode, x.IsActive);
    }
}

public sealed record CreatePositionCommand(Guid OrganizationId, Guid OrganizationUnitId, Guid? JobGradeId,
    Guid? ReportsToPositionId, string Code, string Title, string Requirements, string Responsibilities,
    int ApprovedHeadcount, DateOnly EffectiveFrom, DateOnly? EffectiveTo = null) : ICommand<PositionDto>;
public sealed class CreatePositionValidator : AbstractValidator<CreatePositionCommand>
{
    public CreatePositionValidator() { RuleFor(x => x.OrganizationId).NotEmpty(); RuleFor(x => x.OrganizationUnitId).NotEmpty();
        RuleFor(x => x.Code).NotEmpty().MaximumLength(32); RuleFor(x => x.Title).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Requirements).MaximumLength(4000); RuleFor(x => x.Responsibilities).MaximumLength(4000);
        RuleFor(x => x.ApprovedHeadcount).GreaterThan(0); RuleFor(x => x.EffectiveFrom).NotEmpty();
        RuleFor(x => x.EffectiveTo).Must((command, end) => !end.HasValue || end.Value >= command.EffectiveFrom)
            .WithMessage("Effective end date must be on or after the start date."); }
}
public sealed class CreatePositionHandler(IHrDbContext db, ITenantContext tenant)
    : IRequestHandler<CreatePositionCommand, Result<PositionDto>>
{
    public async Task<Result<PositionDto>> Handle(CreatePositionCommand r, CancellationToken ct)
    {
        if (!await db.OrganizationUnits.AnyAsync(x => x.Id == r.OrganizationUnitId && x.OrganizationId == r.OrganizationId, ct))
            return Error.Validation("hr.position.unit_invalid", "Position unit must belong to the selected organization.");
        if (r.JobGradeId.HasValue && !await db.JobGrades.AnyAsync(x => x.Id == r.JobGradeId, ct)) return Error.NotFound("hr.grade.not_found", "Job grade not found.");
        if (r.ReportsToPositionId.HasValue && !await db.Positions.AnyAsync(x => x.Id == r.ReportsToPositionId && x.OrganizationId == r.OrganizationId, ct))
            return Error.Validation("hr.position.manager_invalid", "Reporting position must belong to the same organization.");
        var code = r.Code.Trim().ToUpperInvariant();
        if (await db.Positions.AnyAsync(x => x.OrganizationId == r.OrganizationId && x.Code == code, ct)) return Error.Conflict("hr.position.duplicate", $"Position '{code}' already exists.");
        var result = Position.Create(tenant.TenantId, r.OrganizationId, r.OrganizationUnitId, r.JobGradeId, r.ReportsToPositionId,
            code, r.Title, r.Requirements, r.Responsibilities, r.ApprovedHeadcount, r.EffectiveFrom, r.EffectiveTo);
        if (result.IsFailure) return result.Error;
        var x = result.Value; db.Positions.Add(x); await db.SaveChangesAsync(ct);
        return new PositionDto(x.Id, x.OrganizationId, x.OrganizationUnitId, x.JobGradeId, x.ReportsToPositionId, x.Code,
            x.Title, x.ApprovedHeadcount, x.OccupiedHeadcount, x.EffectiveFrom, x.EffectiveTo, x.IsActive, x.Requirements, x.Responsibilities);
    }
}
