using System.Net;
using System.Net.Http.Json;
using ERP.Modules.Finance.Application.Accounts;
using ERP.Modules.Finance.Application.Reports;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Shouldly;
using Xunit;

namespace ERP.IntegrationTests;

public sealed class ErpWebFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Database:Provider", "InMemory");
        builder.UseSetting("Database:InMemoryName", $"ERP_Integration_{Guid.NewGuid()}");
        builder.UseSetting("Authentication:Mode", "Development");
        builder.UseSetting("Messaging:Transport", "InProcess");
        builder.UseSetting("Cache:Provider", "Memory");
    }
}

public sealed class FinanceApiIntegrationTests(ErpWebFactory factory) : IClassFixture<ErpWebFactory>
{
    private static readonly string[] AccountantPermissions = ["finance.accounts.read", "finance.journals.read"];

    [Fact]
    public async Task HealthAndFinanceEndpoints_WorkEndToEnd()
    {
        var client = factory.CreateClient();

        var live = await client.GetAsync("/health/live");
        live.StatusCode.ShouldBe(HttpStatusCode.OK);

        var seed = await client.PostAsJsonAsync("/api/v1/finance/accounts/seed-standard", new { Currency = "USD" });
        seed.StatusCode.ShouldBe(HttpStatusCode.OK);

        var accounts = await client.GetFromJsonAsync<List<AccountDto>>("/api/v1/finance/accounts");
        accounts.ShouldNotBeNull();
        accounts.Count.ShouldBeGreaterThan(10);

        var tb = await client.GetFromJsonAsync<TrialBalanceReportDto>("/api/v1/finance/reports/trial-balance");
        tb.ShouldNotBeNull();
        tb.TotalDebits.ShouldBe(tb.TotalCredits);

        var invRes = await client.PostAsJsonAsync("/api/v1/finance/invoices", new
        {
            Type = 1,
            PartyName = "Test Customer",
            IssueDate = "2026-12-03",
            DueDate = "2026-12-31",
            TotalAmount = 300m,
            Currency = "USD",
            IssueImmediately = true
        });
        invRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        var roleRes = await client.PostAsJsonAsync("/api/v1/identity/roles", new
        {
            Name = "Accountant",
            Description = "GL operator",
            Permissions = AccountantPermissions
        });
        roleRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        var whRes = await client.PostAsJsonAsync("/api/v1/inventory/warehouses", new
        {
            Code = "WH-MAIN",
            Name = "Main Hub",
            Address = "Addis Ababa"
        });
        whRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        var skuRes = await client.PostAsJsonAsync("/api/v1/inventory/items", new
        {
            Sku = "SKU-100",
            Name = "Industrial Bearing",
            Uom = "EA",
            ReorderPoint = 5m
        });
        skuRes.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task PermissionGuard_BlocksMissingPermission()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Dev-Permissions", "finance.accounts.read");

        var response = await client.PostAsJsonAsync("/api/v1/finance/accounts", new
        {
            Code = "9999",
            Name = "Unauthorized Account",
            Type = 1,
            Currency = "USD"
        });

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
