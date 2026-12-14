using ERP.SharedKernel.Primitives;
using ERP.SharedKernel.Results;

namespace ERP.Modules.Sales.Domain.Crm;

public enum OpportunityStage { Lead, Qualified, Proposal, Negotiation, Won, Lost }

public sealed class SalesOpportunity : AggregateRoot, IAuditable
{
    private SalesOpportunity() { }
    public string Name { get; private set; } = string.Empty;
    public Guid? CustomerId { get; private set; }
    public Guid? ContactId { get; private set; }
    public decimal Amount { get; private set; }
    public int ProbabilityPercent { get; private set; }
    public DateOnly ExpectedCloseDate { get; private set; }
    public OpportunityStage Stage { get; private set; }
    public string? LossReason { get; private set; }

    public static Result<SalesOpportunity> Create(Guid tenantId, string name, Guid? customerId, Guid? contactId, decimal amount, int probabilityPercent, DateOnly closeDate)
    {
        if (string.IsNullOrWhiteSpace(name)) return Error.Validation("sales.opportunity.name_required", "Opportunity name is required.");
        if (amount <= 0) return Error.Validation("sales.opportunity.amount_invalid", "Opportunity amount must be greater than zero.");
        if (probabilityPercent is < 0 or > 100) return Error.Validation("sales.opportunity.probability_invalid", "Probability must be between 0 and 100 percent.");
        if (closeDate < DateOnly.FromDateTime(DateTime.UtcNow)) return Error.Validation("sales.opportunity.close_date_past", "Expected close date cannot be in the past.");
        var opportunity = new SalesOpportunity { Name = name.Trim(), CustomerId = customerId, ContactId = contactId, Amount = decimal.Round(amount, 4), ProbabilityPercent = probabilityPercent, ExpectedCloseDate = closeDate, Stage = OpportunityStage.Lead };
        opportunity.AssignTenant(tenantId);
        return opportunity;
    }

    public Result MoveTo(OpportunityStage stage, string? lossReason = null)
    {
        if (!Enum.IsDefined(stage)) return Error.Validation("sales.opportunity.stage_invalid", "Opportunity stage is invalid.");
        if (Stage is OpportunityStage.Won or OpportunityStage.Lost) return Error.Conflict("sales.opportunity.closed", "A closed opportunity cannot be moved.");
        if (stage == Stage) return Error.Conflict("sales.opportunity.unchanged", "Opportunity is already in that stage.");
        if (stage == OpportunityStage.Lost && string.IsNullOrWhiteSpace(lossReason)) return Error.Validation("sales.opportunity.loss_reason_required", "A reason is required when an opportunity is lost.");
        Stage = stage;
        LossReason = stage == OpportunityStage.Lost ? lossReason!.Trim() : null;
        return Result.Success();
    }
}
