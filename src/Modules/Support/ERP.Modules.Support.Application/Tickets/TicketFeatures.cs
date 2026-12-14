using ERP.Modules.Support.Contracts;
using ERP.Modules.Support.Domain.Tickets;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Support.Application.Tickets;

public interface ISupportDbContext
{
    DbSet<SupportTicket> Tickets { get; }
    DbSet<KnowledgeArticle> KnowledgeArticles { get; }
    DbSet<WarrantyRecord> WarrantyRecords { get; }
    DbSet<FieldServiceDispatch> FieldServiceDispatches { get; }
    void StageIntegrationEvent(IIntegrationEvent integrationEvent);
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public sealed record TicketDto(Guid Id, string TicketNumber, string CustomerName, string Subject, TicketPriority Priority, TicketStatus Status, DateTimeOffset SlaDueAt);

public sealed record CreateTicketCommand(string CustomerName, string Subject, TicketPriority Priority = TicketPriority.Normal) : ICommand<TicketDto>;
public sealed class CreateTicketValidator : AbstractValidator<CreateTicketCommand>
{
    public CreateTicketValidator()
    {
        RuleFor(x => x.CustomerName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Subject).NotEmpty().MaximumLength(300);
    }
}

public sealed class CreateTicketHandler(ISupportDbContext db, ITenantContext tenantContext, IDateTimeProvider clock)
    : IRequestHandler<CreateTicketCommand, Result<TicketDto>>
{
    public async Task<Result<TicketDto>> Handle(CreateTicketCommand request, CancellationToken ct)
    {
        var count = await db.Tickets.CountAsync(ct);
        var no = $"TKT-{clock.TodayUtc:yyyyMM}-{count + 1:D4}";
        var res = SupportTicket.Open(tenantContext.TenantId, no, request.CustomerName, request.Subject, request.Priority, clock.UtcNow);
        if (res.IsFailure) return res.Error;

        var t = res.Value;
        db.Tickets.Add(t);
        await db.SaveChangesAsync(ct);
        return new TicketDto(t.Id, t.TicketNumber, t.CustomerName, t.Subject, t.Priority, t.Status, t.SlaDueAt);
    }
}

public sealed record EscalateTicketCommand(Guid TicketId) : ICommand;
public sealed class EscalateTicketHandler(ISupportDbContext db, ITenantContext tenantContext) : IRequestHandler<EscalateTicketCommand, Result>
{
    public async Task<Result> Handle(EscalateTicketCommand request, CancellationToken ct)
    {
        var t = await db.Tickets.FirstOrDefaultAsync(x => x.Id == request.TicketId, ct);
        if (t is null) return Error.NotFound("support.ticket.not_found", "Ticket not found.");
        var res = t.Escalate();
        if (res.IsFailure) return res;
        db.StageIntegrationEvent(new TicketEscalated(tenantContext.TenantId, t.Id, t.TicketNumber, t.Priority.ToString()));
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record ResolveTicketCommand(Guid TicketId) : ICommand;
public sealed class ResolveTicketHandler(ISupportDbContext db, ITenantContext tenantContext) : IRequestHandler<ResolveTicketCommand, Result>
{
    public async Task<Result> Handle(ResolveTicketCommand request, CancellationToken ct)
    {
        var t = await db.Tickets.FirstOrDefaultAsync(x => x.Id == request.TicketId, ct);
        if (t is null) return Error.NotFound("support.ticket.not_found", "Ticket not found.");
        var res = t.Resolve();
        if (res.IsFailure) return res;
        db.StageIntegrationEvent(new TicketResolved(tenantContext.TenantId, t.Id, t.TicketNumber));
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record GetTicketsQuery : IQuery<IReadOnlyList<TicketDto>>;
public sealed class GetTicketsHandler(ISupportDbContext db) : IRequestHandler<GetTicketsQuery, Result<IReadOnlyList<TicketDto>>>
{
    public async Task<Result<IReadOnlyList<TicketDto>>> Handle(GetTicketsQuery request, CancellationToken ct) =>
        await db.Tickets.AsNoTracking().OrderByDescending(t => t.CreatedAt).Take(100)
            .Select(t => new TicketDto(t.Id, t.TicketNumber, t.CustomerName, t.Subject, t.Priority, t.Status, t.SlaDueAt))
            .ToListAsync(ct);
}
