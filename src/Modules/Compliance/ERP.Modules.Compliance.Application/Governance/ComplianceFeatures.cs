using ERP.Modules.Compliance.Contracts;
using ERP.Modules.Compliance.Domain.Governance;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Compliance.Application.Governance;

public interface IComplianceDbContext
{
    DbSet<RiskItem> Risks { get; }
    DbSet<SodRule> SodRules { get; }
    DbSet<AuditLogEntry> AuditLogs { get; }
    void StageIntegrationEvent(IIntegrationEvent integrationEvent);
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public sealed record RiskDto(Guid Id, string Title, int Likelihood, int Impact, int RiskScore, string MitigationPlan, string Status);
public sealed record SodRuleDto(Guid Id, string RoleA, string RoleB, string ConflictDescription);

public sealed record CreateRiskCommand(string Title, int Likelihood, int Impact, string MitigationPlan) : ICommand<RiskDto>;
public sealed class CreateRiskValidator : AbstractValidator<CreateRiskCommand>
{
    public CreateRiskValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Likelihood).InclusiveBetween(1, 5);
        RuleFor(x => x.Impact).InclusiveBetween(1, 5);
    }
}

public sealed class CreateRiskHandler(IComplianceDbContext db, ITenantContext tenantContext) : IRequestHandler<CreateRiskCommand, Result<RiskDto>>
{
    public async Task<Result<RiskDto>> Handle(CreateRiskCommand request, CancellationToken ct)
    {
        var res = RiskItem.Create(tenantContext.TenantId, request.Title, request.Likelihood, request.Impact, request.MitigationPlan);
        if (res.IsFailure) return res.Error;
        var r = res.Value;
        db.Risks.Add(r);
        await db.SaveChangesAsync(ct);
        return new RiskDto(r.Id, r.Title, r.Likelihood, r.Impact, r.RiskScore, r.MitigationPlan, r.Status);
    }
}

public sealed record GetRisksQuery : IQuery<IReadOnlyList<RiskDto>>;
public sealed class GetRisksHandler(IComplianceDbContext db) : IRequestHandler<GetRisksQuery, Result<IReadOnlyList<RiskDto>>>
{
    public async Task<Result<IReadOnlyList<RiskDto>>> Handle(GetRisksQuery request, CancellationToken ct) =>
        await db.Risks.AsNoTracking().OrderByDescending(r => r.Likelihood * r.Impact)
            .Select(r => new RiskDto(r.Id, r.Title, r.Likelihood, r.Impact, r.RiskScore, r.MitigationPlan, r.Status))
            .ToListAsync(ct);
}

public sealed record CreateSodRuleCommand(string RoleA, string RoleB, string ConflictDescription) : ICommand<SodRuleDto>;
public sealed class CreateSodRuleHandler(IComplianceDbContext db, ITenantContext tenantContext) : IRequestHandler<CreateSodRuleCommand, Result<SodRuleDto>>
{
    public async Task<Result<SodRuleDto>> Handle(CreateSodRuleCommand request, CancellationToken ct)
    {
        var res = SodRule.Create(tenantContext.TenantId, request.RoleA, request.RoleB, request.ConflictDescription);
        if (res.IsFailure) return res.Error;
        var s = res.Value;
        db.SodRules.Add(s);
        await db.SaveChangesAsync(ct);
        return new SodRuleDto(s.Id, s.RoleA, s.RoleB, s.ConflictDescription);
    }
}

public sealed record GetSodRulesQuery : IQuery<IReadOnlyList<SodRuleDto>>;
public sealed class GetSodRulesHandler(IComplianceDbContext db) : IRequestHandler<GetSodRulesQuery, Result<IReadOnlyList<SodRuleDto>>>
{
    public async Task<Result<IReadOnlyList<SodRuleDto>>> Handle(GetSodRulesQuery request, CancellationToken ct) =>
        await db.SodRules.AsNoTracking().Select(s => new SodRuleDto(s.Id, s.RoleA, s.RoleB, s.ConflictDescription)).ToListAsync(ct);
}
