using ERP.Modules.Quality.Application.Abstractions;
using ERP.Modules.Quality.Domain.Inspections;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Quality.Application.Inspections;

public sealed record InspectionPlanDto(Guid Id, string Code, string Name, InspectionStage Stage, string ChecklistCriteria, bool IsActive);
public sealed record CalibrationRecordDto(Guid Id, string EquipmentCode, string EquipmentName, DateOnly LastCalibratedDate, DateOnly NextDueDate, string? CertificateNumber, bool IsOverdue);

public sealed record CreateInspectionPlanCommand(string Code, string Name, InspectionStage Stage, string ChecklistCriteria) : ICommand<InspectionPlanDto>;

public sealed class CreateInspectionPlanValidator : AbstractValidator<CreateInspectionPlanCommand>
{
    public CreateInspectionPlanValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(40);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.ChecklistCriteria).NotEmpty().MaximumLength(1000);
    }
}

public sealed class CreateInspectionPlanHandler(IQualityDbContext db, ITenantContext tenantContext)
    : IRequestHandler<CreateInspectionPlanCommand, Result<InspectionPlanDto>>
{
    public async Task<Result<InspectionPlanDto>> Handle(CreateInspectionPlanCommand request, CancellationToken ct)
    {
        var created = InspectionPlan.Create(tenantContext.TenantId, request.Code, request.Name, request.Stage, request.ChecklistCriteria);
        if (created.IsFailure) return created.Error;

        db.InspectionPlans.Add(created.Value);
        await db.SaveChangesAsync(ct);
        var p = created.Value;
        return new InspectionPlanDto(p.Id, p.Code, p.Name, p.Stage, p.ChecklistCriteria, p.IsActive);
    }
}

public sealed record GetInspectionPlansQuery : IQuery<IReadOnlyList<InspectionPlanDto>>;
public sealed class GetInspectionPlansHandler(IQualityDbContext db)
    : IRequestHandler<GetInspectionPlansQuery, Result<IReadOnlyList<InspectionPlanDto>>>
{
    public async Task<Result<IReadOnlyList<InspectionPlanDto>>> Handle(GetInspectionPlansQuery request, CancellationToken ct) =>
        await db.InspectionPlans.AsNoTracking().OrderBy(x => x.Code)
            .Select(p => new InspectionPlanDto(p.Id, p.Code, p.Name, p.Stage, p.ChecklistCriteria, p.IsActive))
            .ToListAsync(ct);
}

public sealed record RecordCalibrationCommand(
    string EquipmentCode,
    string EquipmentName,
    DateOnly LastCalibratedDate,
    DateOnly NextDueDate,
    string? CertificateNumber = null) : ICommand<CalibrationRecordDto>;

public sealed class RecordCalibrationValidator : AbstractValidator<RecordCalibrationCommand>
{
    public RecordCalibrationValidator()
    {
        RuleFor(x => x.EquipmentCode).NotEmpty().MaximumLength(40);
        RuleFor(x => x.EquipmentName).NotEmpty().MaximumLength(150);
    }
}

public sealed class RecordCalibrationHandler(IQualityDbContext db, ITenantContext tenantContext, IDateTimeProvider clock)
    : IRequestHandler<RecordCalibrationCommand, Result<CalibrationRecordDto>>
{
    public async Task<Result<CalibrationRecordDto>> Handle(RecordCalibrationCommand request, CancellationToken ct)
    {
        var created = CalibrationRecord.Create(tenantContext.TenantId, request.EquipmentCode, request.EquipmentName,
            request.LastCalibratedDate, request.NextDueDate, request.CertificateNumber);
        if (created.IsFailure) return created.Error;

        db.CalibrationRecords.Add(created.Value);
        await db.SaveChangesAsync(ct);
        var c = created.Value;
        return new CalibrationRecordDto(c.Id, c.EquipmentCode, c.EquipmentName, c.LastCalibratedDate, c.NextDueDate, c.CertificateNumber, c.NextDueDate < clock.TodayUtc);
    }
}

public sealed record GetCalibrationRecordsQuery : IQuery<IReadOnlyList<CalibrationRecordDto>>;
public sealed class GetCalibrationRecordsHandler(IQualityDbContext db, IDateTimeProvider clock)
    : IRequestHandler<GetCalibrationRecordsQuery, Result<IReadOnlyList<CalibrationRecordDto>>>
{
    public async Task<Result<IReadOnlyList<CalibrationRecordDto>>> Handle(GetCalibrationRecordsQuery request, CancellationToken ct)
    {
        var today = clock.TodayUtc;
        var items = await db.CalibrationRecords.AsNoTracking().OrderBy(x => x.NextDueDate).ToListAsync(ct);
        return items.Select(c => new CalibrationRecordDto(c.Id, c.EquipmentCode, c.EquipmentName, c.LastCalibratedDate, c.NextDueDate, c.CertificateNumber, c.NextDueDate < today)).ToList();
    }
}
