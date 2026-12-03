using ERP.Modules.Finance.Domain.Accounts;
using ERP.Modules.Finance.Domain.Journals;
using ERP.Modules.Finance.Domain.Periods;
using Shouldly;
using Xunit;

namespace ERP.Modules.Finance.Tests;

public sealed class JournalEntryDomainTests
{
    private static readonly Guid TenantId = Guid.CreateVersion7();

    [Fact]
    public void Post_BalancedEntryInOpenPeriod_TransitionsToPosted()
    {
        var cash = Account.Create(TenantId, "1010", "Cash", AccountType.Asset).Value;
        var revenue = Account.Create(TenantId, "4010", "Sales", AccountType.Revenue).Value;
        var period = FiscalPeriod.Create(TenantId, 2026, 12).Value;
        var accounts = new Dictionary<Guid, Account> { [cash.Id] = cash, [revenue.Id] = revenue };

        var entry = JournalEntry.CreateDraft(TenantId, "JE-202612-0001", new DateOnly(2026, 12, 3), "INV-1", "Sale").Value;
        entry.AddLine(cash.Id, 250m, 0m).IsSuccess.ShouldBeTrue();
        entry.AddLine(revenue.Id, 0m, 250m).IsSuccess.ShouldBeTrue();

        var result = entry.Post(period, accounts, DateTimeOffset.UtcNow, "tester");

        result.IsSuccess.ShouldBeTrue();
        entry.Status.ShouldBe(JournalStatus.Posted);
        entry.IsBalanced.ShouldBeTrue();
    }

    [Fact]
    public void Post_UnbalancedEntry_ReturnsValidationFailure()
    {
        var cash = Account.Create(TenantId, "1010", "Cash", AccountType.Asset).Value;
        var revenue = Account.Create(TenantId, "4010", "Sales", AccountType.Revenue).Value;
        var period = FiscalPeriod.Create(TenantId, 2026, 12).Value;
        var accounts = new Dictionary<Guid, Account> { [cash.Id] = cash, [revenue.Id] = revenue };

        var entry = JournalEntry.CreateDraft(TenantId, "JE-202612-0002", new DateOnly(2026, 12, 3), "INV-2", null).Value;
        entry.AddLine(cash.Id, 250m, 0m);
        entry.AddLine(revenue.Id, 0m, 200m);

        var result = entry.Post(period, accounts, DateTimeOffset.UtcNow, "tester");

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("finance.journal.unbalanced");
        entry.Status.ShouldBe(JournalStatus.Draft);
    }

    [Fact]
    public void Post_ClosedPeriod_ReturnsConflict()
    {
        var cash = Account.Create(TenantId, "1010", "Cash", AccountType.Asset).Value;
        var revenue = Account.Create(TenantId, "4010", "Sales", AccountType.Revenue).Value;
        var period = FiscalPeriod.Create(TenantId, 2026, 12).Value;
        period.Close(DateTimeOffset.UtcNow, "controller");
        var accounts = new Dictionary<Guid, Account> { [cash.Id] = cash, [revenue.Id] = revenue };

        var entry = JournalEntry.CreateDraft(TenantId, "JE-202612-0003", new DateOnly(2026, 12, 3), "INV-3", null).Value;
        entry.AddLine(cash.Id, 100m, 0m);
        entry.AddLine(revenue.Id, 0m, 100m);

        var result = entry.Post(period, accounts, DateTimeOffset.UtcNow, "tester");

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("finance.journal.period_closed");
    }

    [Fact]
    public void Post_SummaryAccount_ReturnsValidationFailure()
    {
        var header = Account.Create(TenantId, "1000", "Assets", AccountType.Asset, isPostable: false).Value;
        var revenue = Account.Create(TenantId, "4010", "Sales", AccountType.Revenue).Value;
        var period = FiscalPeriod.Create(TenantId, 2026, 12).Value;
        var accounts = new Dictionary<Guid, Account> { [header.Id] = header, [revenue.Id] = revenue };

        var entry = JournalEntry.CreateDraft(TenantId, "JE-202612-0004", new DateOnly(2026, 12, 3), "INV-4", null).Value;
        entry.AddLine(header.Id, 100m, 0m);
        entry.AddLine(revenue.Id, 0m, 100m);

        var result = entry.Post(period, accounts, DateTimeOffset.UtcNow, "tester");

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("finance.account.not_postable");
    }
}
