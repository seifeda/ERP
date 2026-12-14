using ERP.Modules.Compliance.Domain.Governance;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Compliance.Application.Governance;

public sealed record SodEvaluationDto(bool HasConflicts, IReadOnlyList<SodRuleDto> Conflicts);
public sealed record AuditLogDto(Guid Id, string Module, string Action, string ActorId, string EntityReference, string Details, DateTimeOffset OccurredAt);

public sealed record EvaluateSodConflictsQuery(IReadOnlyList<string> AssignedRoles) : IQuery<SodEvaluationDto>;
public sealed class EvaluateSodConflictsHandler(IComplianceDbContext db) : IRequestHandler<EvaluateSodConflictsQuery, Result<SodEvaluationDto>>
{
    public async Task<Result<SodEvaluationDto>> Handle(EvaluateSodConflictsQuery request, CancellationToken ct)
    {
        var roleSet = request.AssignedRoles
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(r => r.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var rules = await db.SodRules.AsNoTracking().ToListAsync(ct);
        var conflicts = rules
            .Where(r => roleSet.Contains(r.RoleA) && roleSet.Contains(r.RoleB))
            .Select(r => new SodRuleDto(r.Id, r.RoleA, r.RoleB, r.ConflictDescription))
            .ToList();

        return new SodEvaluationDto(conflicts.Count > 0, conflicts);
    }
}

public sealed record RecordAuditLogCommand(string Module, string Action, string EntityReference, string Details) : ICommand<AuditLogDto>;
public sealed class RecordAuditLogHandler(
    IComplianceDbContext db,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IRequestHandler<RecordAuditLogCommand, Result<AuditLogDto>>
{
    public async Task<Result<AuditLogDto>> Handle(RecordAuditLogCommand request, CancellationToken ct)
    {
        var created = AuditLogEntry.Record(tenantContext.TenantId, request.Module, request.Action, currentUser.UserId, request.EntityReference, request.Details, clock.UtcNow);
        if (created.IsFailure) return created.Error;

        db.AuditLogs.Add(created.Value);
        await db.SaveChangesAsync(ct);
        var e = created.Value;
        return new AuditLogDto(e.Id, e.Module, e.Action, e.ActorId, e.EntityReference, e.Details, e.OccurredAt);
    }
}

public sealed record GetAuditLogsQuery(string? Module = null, string? Search = null) : IQuery<IReadOnlyList<AuditLogDto>>;
public sealed class GetAuditLogsHandler(IComplianceDbContext db) : IRequestHandler<GetAuditLogsQuery, Result<IReadOnlyList<AuditLogDto>>>
{
    public async Task<Result<IReadOnlyList<AuditLogDto>>> Handle(GetAuditLogsQuery request, CancellationToken ct)
    {
        var q = db.AuditLogs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(request.Module))
            q = q.Where(x => x.Module == request.Module.Trim());
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            q = q.Where(x => x.Action.Contains(term) || x.EntityReference.Contains(term) || x.Details.Contains(term) || x.ActorId.Contains(term));
        }

        return await q.OrderByDescending(x => x.OccurredAt).Take(200)
            .Select(e => new AuditLogDto(e.Id, e.Module, e.Action, e.ActorId, e.EntityReference, e.Details, e.OccurredAt))
            .ToListAsync(ct);
    }
}
