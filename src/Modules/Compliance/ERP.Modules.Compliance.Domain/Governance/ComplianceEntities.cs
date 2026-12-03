using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Compliance.Domain.Governance;

public sealed class RiskItem : AggregateRoot, IAuditable
{
    private RiskItem() { }

    public string Title { get; private set; } = string.Empty;
    public int Likelihood { get; private set; }
    public int Impact { get; private set; }
    public string MitigationPlan { get; private set; } = string.Empty;
    public string Status { get; private set; } = "Open";

    public int RiskScore => Likelihood * Impact;

    public static Result<RiskItem> Create(Guid tenantId, string title, int likelihood, int impact, string mitigationPlan)
    {
        if (string.IsNullOrWhiteSpace(title) || likelihood < 1 || likelihood > 5 || impact < 1 || impact > 5)
            return Error.Validation("compliance.risk.invalid", "Title and likelihood/impact (1-5) are required.");

        var r = new RiskItem
        {
            Title = title.Trim(),
            Likelihood = likelihood,
            Impact = impact,
            MitigationPlan = mitigationPlan.Trim()
        };
        r.AssignTenant(tenantId);
        return r;
    }
}

public sealed class SodRule : AggregateRoot, IAuditable
{
    private SodRule() { }

    public string RoleA { get; private set; } = string.Empty;
    public string RoleB { get; private set; } = string.Empty;
    public string ConflictDescription { get; private set; } = string.Empty;

    public static Result<SodRule> Create(Guid tenantId, string roleA, string roleB, string conflictDescription)
    {
        if (string.IsNullOrWhiteSpace(roleA) || string.IsNullOrWhiteSpace(roleB))
            return Error.Validation("compliance.sod.invalid", "Both conflicting roles are required.");

        var s = new SodRule
        {
            RoleA = roleA.Trim(),
            RoleB = roleB.Trim(),
            ConflictDescription = conflictDescription.Trim()
        };
        s.AssignTenant(tenantId);
        return s;
    }
}
