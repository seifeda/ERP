using ERP.BuildingBlocks.Caching;
using ERP.Modules.Finance.Application.Accounts;
using ERP.Modules.Finance.Application.Journals;
using ERP.Modules.Finance.Application.Reports;
using ERP.Modules.Finance.Domain.Accounts;
using ERP.Modules.Finance.Infrastructure.Persistence;
using ERP.SharedKernel.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using Xunit;

namespace ERP.Modules.Finance.Tests;

public sealed class FinanceHandlerTests
{
    private static FinanceDbContext CreateDbContext(Guid tenantId)
    {
        var tenant = Substitute.For<ITenantContext>();
        tenant.TenantId.Returns(tenantId);
        tenant.HasTenant.Returns(true);

        var user = Substitute.For<ICurrentUser>();
        user.UserId.Returns("test-user");

        var clock = Substitute.For<IDateTimeProvider>();
        clock.UtcNow.Returns(new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero));
        clock.TodayUtc.Returns(new DateOnly(2026, 12, 3));

        var opts = new DbContextOptionsBuilder<FinanceDbContext>()
            .UseInMemoryDatabase($"FinanceTests_{Guid.NewGuid()}")
            .Options;

        return new FinanceDbContext(opts, tenant, user, clock);
    }

    private static DistributedCacheService CreateCache() =>
        new(new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())));

    [Fact]
    public async Task SeedAndPostJournal_UpdatesTrialBalance_AndStagesOutboxEvents()
    {
        var tenantId = Guid.CreateVersion7();
        await using var db = CreateDbContext(tenantId);

        var tenant = Substitute.For<ITenantContext>();
        tenant.TenantId.Returns(tenantId);
        tenant.HasTenant.Returns(true);

        var user = Substitute.For<ICurrentUser>();
        user.UserId.Returns("test-user");

        var clock = Substitute.For<IDateTimeProvider>();
        clock.UtcNow.Returns(new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero));
        clock.TodayUtc.Returns(new DateOnly(2026, 12, 3));

        var cache = CreateCache();

        var seedHandler = new SeedStandardChartHandler(db, tenant, clock, cache);
        var seeded = await seedHandler.Handle(new SeedStandardChartCommand(), CancellationToken.None);
        seeded.IsSuccess.ShouldBeTrue();
        seeded.Value.ShouldBeGreaterThan(0);

        var cash = await db.Accounts.SingleAsync(a => a.Code == "1010");
        var sales = await db.Accounts.SingleAsync(a => a.Code == "4010");

        var jeHandler = new CreateJournalEntryHandler(db, tenant, user, clock);
        var jeResult = await jeHandler.Handle(
            new CreateJournalEntryCommand(
                new DateOnly(2026, 12, 3),
                "INV-100",
                "Customer cash sale",
                "USD",
                [
                    new JournalLineInput(cash.Id, 500m, 0m, "Cash received"),
                    new JournalLineInput(sales.Id, 0m, 500m, "Revenue recognized")
                ],
                PostImmediately: true),
            CancellationToken.None);

        jeResult.IsSuccess.ShouldBeTrue();
        jeResult.Value.TotalDebit.ShouldBe(500m);
        jeResult.Value.TotalCredit.ShouldBe(500m);

        var tbHandler = new GetTrialBalanceHandler(db);
        var tbResult = await tbHandler.Handle(new GetTrialBalanceQuery(), CancellationToken.None);
        tbResult.IsSuccess.ShouldBeTrue();
        tbResult.Value.TotalDebits.ShouldBe(500m);
        tbResult.Value.TotalCredits.ShouldBe(500m);

        var outboxTopics = await db.OutboxMessages.Select(m => m.Topic).ToListAsync();
        outboxTopics.ShouldContain("erp.finance.journal-posted");
        outboxTopics.ShouldContain("erp.finance.audit-event-recorded");
    }
}
