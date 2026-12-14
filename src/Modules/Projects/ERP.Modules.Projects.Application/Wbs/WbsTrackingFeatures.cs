using ERP.Modules.Finance.Contracts;
using ERP.Modules.Projects.Domain.Wbs;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Projects.Application.Wbs;

public sealed record ProjectTaskDto(Guid Id, Guid ProjectId, string ProjectCode, string Title, string AssigneeName, decimal PlannedHours, ProjectTaskStatus Status);
public sealed record ProjectTimeEntryDto(Guid Id, Guid ProjectId, string ProjectCode, string ResourceName, DateOnly WorkDate, decimal Hours, decimal HourlyRate, decimal Amount, bool IsBillable, bool IsBilled);
public sealed record ProjectBillingResultDto(Guid ProjectId, string ProjectCode, int EntriesBilled, decimal TotalBilledAmount, Guid FinanceInvoiceId);

public sealed record CreateProjectTaskCommand(Guid ProjectId, string Title, string AssigneeName, decimal PlannedHours) : ICommand<ProjectTaskDto>;
public sealed class CreateProjectTaskHandler(IProjectsDbContext db, ITenantContext tenantContext) : IRequestHandler<CreateProjectTaskCommand, Result<ProjectTaskDto>>
{
    public async Task<Result<ProjectTaskDto>> Handle(CreateProjectTaskCommand request, CancellationToken ct)
    {
        var proj = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == request.ProjectId, ct);
        if (proj is null) return Error.NotFound("projects.project.not_found", "Project not found.");

        var created = ProjectTask.Create(tenantContext.TenantId, proj.Id, request.Title, request.AssigneeName, request.PlannedHours);
        if (created.IsFailure) return created.Error;

        db.ProjectTasks.Add(created.Value);
        await db.SaveChangesAsync(ct);
        var t = created.Value;
        return new ProjectTaskDto(t.Id, t.ProjectId, proj.Code, t.Title, t.AssigneeName, t.PlannedHours, t.Status);
    }
}

public sealed record GetProjectTasksQuery(Guid? ProjectId = null) : IQuery<IReadOnlyList<ProjectTaskDto>>;
public sealed class GetProjectTasksHandler(IProjectsDbContext db) : IRequestHandler<GetProjectTasksQuery, Result<IReadOnlyList<ProjectTaskDto>>>
{
    public async Task<Result<IReadOnlyList<ProjectTaskDto>>> Handle(GetProjectTasksQuery request, CancellationToken ct)
    {
        var q = db.ProjectTasks.AsNoTracking().AsQueryable();
        if (request.ProjectId.HasValue) q = q.Where(x => x.ProjectId == request.ProjectId.Value);
        var items = await q.OrderByDescending(x => x.CreatedAt).Take(100).ToListAsync(ct);
        var projs = await db.Projects.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Code, ct);
        return items.Select(t => new ProjectTaskDto(t.Id, t.ProjectId, projs.GetValueOrDefault(t.ProjectId, string.Empty), t.Title, t.AssigneeName, t.PlannedHours, t.Status)).ToList();
    }
}

public sealed record LogProjectTimeCommand(Guid ProjectId, Guid? TaskId, string ResourceName, DateOnly WorkDate, decimal Hours, decimal HourlyRate, bool IsBillable = true) : ICommand<ProjectTimeEntryDto>;
public sealed class LogProjectTimeHandler(IProjectsDbContext db, ITenantContext tenantContext) : IRequestHandler<LogProjectTimeCommand, Result<ProjectTimeEntryDto>>
{
    public async Task<Result<ProjectTimeEntryDto>> Handle(LogProjectTimeCommand request, CancellationToken ct)
    {
        var proj = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == request.ProjectId, ct);
        if (proj is null) return Error.NotFound("projects.project.not_found", "Project not found.");

        var created = ProjectTimeEntry.Create(tenantContext.TenantId, proj.Id, request.TaskId, request.ResourceName, request.WorkDate, request.Hours, request.HourlyRate, request.IsBillable);
        if (created.IsFailure) return created.Error;

        db.ProjectTimeEntries.Add(created.Value);
        await db.SaveChangesAsync(ct);
        var e = created.Value;
        return new ProjectTimeEntryDto(e.Id, e.ProjectId, proj.Code, e.ResourceName, e.WorkDate, e.Hours, e.HourlyRate, e.Amount, e.IsBillable, e.IsBilled);
    }
}

public sealed record GetProjectTimeEntriesQuery(Guid? ProjectId = null) : IQuery<IReadOnlyList<ProjectTimeEntryDto>>;
public sealed class GetProjectTimeEntriesHandler(IProjectsDbContext db) : IRequestHandler<GetProjectTimeEntriesQuery, Result<IReadOnlyList<ProjectTimeEntryDto>>>
{
    public async Task<Result<IReadOnlyList<ProjectTimeEntryDto>>> Handle(GetProjectTimeEntriesQuery request, CancellationToken ct)
    {
        var q = db.ProjectTimeEntries.AsNoTracking().AsQueryable();
        if (request.ProjectId.HasValue) q = q.Where(x => x.ProjectId == request.ProjectId.Value);
        var items = await q.OrderByDescending(x => x.WorkDate).Take(100).ToListAsync(ct);
        var projs = await db.Projects.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Code, ct);
        return items.Select(e => new ProjectTimeEntryDto(e.Id, e.ProjectId, projs.GetValueOrDefault(e.ProjectId, string.Empty), e.ResourceName, e.WorkDate, e.Hours, e.HourlyRate, e.Amount, e.IsBillable, e.IsBilled)).ToList();
    }
}

public sealed record BillProjectTimeCommand(Guid ProjectId, string CustomerName, string Currency = "USD") : ICommand<ProjectBillingResultDto>;
public sealed class BillProjectTimeHandler(
    IProjectsDbContext db,
    IFinancePostingContract financePosting,
    IDateTimeProvider clock) : IRequestHandler<BillProjectTimeCommand, Result<ProjectBillingResultDto>>
{
    public async Task<Result<ProjectBillingResultDto>> Handle(BillProjectTimeCommand request, CancellationToken ct)
    {
        var proj = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == request.ProjectId, ct);
        if (proj is null) return Error.NotFound("projects.project.not_found", "Project not found.");

        var unbilled = await db.ProjectTimeEntries
            .Where(x => x.ProjectId == proj.Id && x.IsBillable && !x.IsBilled)
            .ToListAsync(ct);

        if (unbilled.Count == 0)
            return Error.Conflict("projects.billing.nothing_to_bill", "No unbilled billable time entries exist for this project.");

        var total = unbilled.Sum(x => x.Amount);
        if (total <= 0m)
            return Error.Conflict("projects.billing.zero_total", "Total billable amount must be positive.");

        var invRes = await financePosting.CreateReceivableInvoiceAsync(
            request.CustomerName,
            clock.TodayUtc,
            clock.TodayUtc.AddDays(30),
            total,
            request.Currency,
            $"Project T&M Billing for {proj.Code} ({unbilled.Count} time entries)",
            ct);

        if (invRes.IsFailure) return invRes.Error;

        foreach (var entry in unbilled) entry.MarkBilled();
        await db.SaveChangesAsync(ct);

        return new ProjectBillingResultDto(proj.Id, proj.Code, unbilled.Count, total, invRes.Value);
    }
}
