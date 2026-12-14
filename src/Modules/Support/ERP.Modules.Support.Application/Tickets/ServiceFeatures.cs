using ERP.Modules.Support.Domain.Tickets;
using ERP.SharedKernel.Abstractions;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace ERP.Modules.Support.Application.Tickets;

public sealed record KnowledgeArticleDto(Guid Id, string Code, string Title, string Category, string Body, bool IsPublished);
public sealed record WarrantyDto(Guid Id, string SerialNumber, string CustomerName, string ProductName, DateOnly StartDate, DateOnly EndDate, bool IsActive);
public sealed record FieldServiceDispatchDto(Guid Id, string DispatchNumber, Guid? TicketId, string CustomerName, string TechnicianName, string SiteAddress, DateOnly ScheduledDate, FieldServiceStatus Status);

public sealed record CreateKnowledgeArticleCommand(string Title, string Category, string Body) : ICommand<KnowledgeArticleDto>;
public sealed class CreateKnowledgeArticleHandler(ISupportDbContext db, ITenantContext tenantContext) : IRequestHandler<CreateKnowledgeArticleCommand, Result<KnowledgeArticleDto>>
{
    public async Task<Result<KnowledgeArticleDto>> Handle(CreateKnowledgeArticleCommand request, CancellationToken ct)
    {
        var count = await db.KnowledgeArticles.CountAsync(ct);
        var created = KnowledgeArticle.Create(tenantContext.TenantId, $"KB-{count + 1:D4}", request.Title, request.Category, request.Body);
        if (created.IsFailure) return created.Error;

        db.KnowledgeArticles.Add(created.Value);
        await db.SaveChangesAsync(ct);
        var a = created.Value;
        return new KnowledgeArticleDto(a.Id, a.Code, a.Title, a.Category, a.Body, a.IsPublished);
    }
}

public sealed record GetKnowledgeArticlesQuery(string? Search = null) : IQuery<IReadOnlyList<KnowledgeArticleDto>>;
public sealed class GetKnowledgeArticlesHandler(ISupportDbContext db) : IRequestHandler<GetKnowledgeArticlesQuery, Result<IReadOnlyList<KnowledgeArticleDto>>>
{
    public async Task<Result<IReadOnlyList<KnowledgeArticleDto>>> Handle(GetKnowledgeArticlesQuery request, CancellationToken ct)
    {
        var q = db.KnowledgeArticles.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            q = q.Where(x => x.Title.Contains(term) || x.Body.Contains(term) || x.Category.Contains(term));
        }
        return await q.OrderByDescending(x => x.CreatedAt).Take(100)
            .Select(a => new KnowledgeArticleDto(a.Id, a.Code, a.Title, a.Category, a.Body, a.IsPublished))
            .ToListAsync(ct);
    }
}

public sealed record RegisterWarrantyCommand(string SerialNumber, string CustomerName, string ProductName, DateOnly StartDate, DateOnly EndDate) : ICommand<WarrantyDto>;
public sealed class RegisterWarrantyHandler(ISupportDbContext db, ITenantContext tenantContext, IDateTimeProvider clock) : IRequestHandler<RegisterWarrantyCommand, Result<WarrantyDto>>
{
    public async Task<Result<WarrantyDto>> Handle(RegisterWarrantyCommand request, CancellationToken ct)
    {
        var created = WarrantyRecord.Create(tenantContext.TenantId, request.SerialNumber, request.CustomerName, request.ProductName, request.StartDate, request.EndDate);
        if (created.IsFailure) return created.Error;

        db.WarrantyRecords.Add(created.Value);
        await db.SaveChangesAsync(ct);
        var w = created.Value;
        return new WarrantyDto(w.Id, w.SerialNumber, w.CustomerName, w.ProductName, w.StartDate, w.EndDate, w.EndDate >= clock.TodayUtc);
    }
}

public sealed record GetWarrantiesQuery : IQuery<IReadOnlyList<WarrantyDto>>;
public sealed class GetWarrantiesHandler(ISupportDbContext db, IDateTimeProvider clock) : IRequestHandler<GetWarrantiesQuery, Result<IReadOnlyList<WarrantyDto>>>
{
    public async Task<Result<IReadOnlyList<WarrantyDto>>> Handle(GetWarrantiesQuery request, CancellationToken ct)
    {
        var today = clock.TodayUtc;
        var items = await db.WarrantyRecords.AsNoTracking().OrderByDescending(x => x.EndDate).Take(100).ToListAsync(ct);
        return items.Select(w => new WarrantyDto(w.Id, w.SerialNumber, w.CustomerName, w.ProductName, w.StartDate, w.EndDate, w.EndDate >= today)).ToList();
    }
}

public sealed record ScheduleFieldServiceCommand(Guid? TicketId, string CustomerName, string TechnicianName, string SiteAddress, DateOnly ScheduledDate) : ICommand<FieldServiceDispatchDto>;
public sealed class ScheduleFieldServiceHandler(ISupportDbContext db, ITenantContext tenantContext, IDateTimeProvider clock) : IRequestHandler<ScheduleFieldServiceCommand, Result<FieldServiceDispatchDto>>
{
    public async Task<Result<FieldServiceDispatchDto>> Handle(ScheduleFieldServiceCommand request, CancellationToken ct)
    {
        var count = await db.FieldServiceDispatches.CountAsync(ct);
        var number = $"FS-{clock.TodayUtc:yyyyMM}-{count + 1:D4}";
        var created = FieldServiceDispatch.Create(tenantContext.TenantId, number, request.TicketId, request.CustomerName, request.TechnicianName, request.SiteAddress, request.ScheduledDate);
        if (created.IsFailure) return created.Error;

        db.FieldServiceDispatches.Add(created.Value);
        await db.SaveChangesAsync(ct);
        var d = created.Value;
        return new FieldServiceDispatchDto(d.Id, d.DispatchNumber, d.TicketId, d.CustomerName, d.TechnicianName, d.SiteAddress, d.ScheduledDate, d.Status);
    }
}

public sealed record CompleteFieldServiceCommand(Guid DispatchId) : ICommand;
public sealed class CompleteFieldServiceHandler(ISupportDbContext db) : IRequestHandler<CompleteFieldServiceCommand, Result>
{
    public async Task<Result> Handle(CompleteFieldServiceCommand request, CancellationToken ct)
    {
        var d = await db.FieldServiceDispatches.FirstOrDefaultAsync(x => x.Id == request.DispatchId, ct);
        if (d is null) return Error.NotFound("support.dispatch.not_found", "Field service dispatch not found.");
        d.Complete();
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public sealed record GetFieldServiceDispatchesQuery : IQuery<IReadOnlyList<FieldServiceDispatchDto>>;
public sealed class GetFieldServiceDispatchesHandler(ISupportDbContext db) : IRequestHandler<GetFieldServiceDispatchesQuery, Result<IReadOnlyList<FieldServiceDispatchDto>>>
{
    public async Task<Result<IReadOnlyList<FieldServiceDispatchDto>>> Handle(GetFieldServiceDispatchesQuery request, CancellationToken ct) =>
        await db.FieldServiceDispatches.AsNoTracking().OrderByDescending(x => x.ScheduledDate).Take(100)
            .Select(d => new FieldServiceDispatchDto(d.Id, d.DispatchNumber, d.TicketId, d.CustomerName, d.TechnicianName, d.SiteAddress, d.ScheduledDate, d.Status))
            .ToListAsync(ct);
}
