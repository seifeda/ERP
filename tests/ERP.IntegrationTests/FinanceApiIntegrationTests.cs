using System.Net;
using System.Net.Http.Json;
using ERP.Modules.Finance.Application.Accounts;
using ERP.Modules.Finance.Application.Reports;
using ERP.Modules.Inventory.Application.Stock;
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

        var wh = await whRes.Content.ReadFromJsonAsync<IdDto>();
        var sku = await skuRes.Content.ReadFromJsonAsync<IdDto>();
        wh.ShouldNotBeNull();
        sku.ShouldNotBeNull();

        var vendorRes = await client.PostAsJsonAsync("/api/v1/procurement/vendors", new { Code = "V-01", Name = "Steel Co" });
        vendorRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var vendor = await vendorRes.Content.ReadFromJsonAsync<IdDto>();

        var poRes = await client.PostAsJsonAsync("/api/v1/procurement/orders", new
        {
            VendorId = vendor!.Id,
            OrderDate = "2026-12-03",
            Currency = "USD",
            Lines = new[] { new { StockItemId = sku.Id, ItemLabel = "Industrial Bearing", Quantity = 10m, UnitPrice = 20m } },
            ApproveImmediately = true
        });
        poRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var po = await poRes.Content.ReadFromJsonAsync<IdDto>();

        var grRes = await client.PostAsJsonAsync("/api/v1/procurement/receipts", new
        {
            PurchaseOrderId = po!.Id,
            WarehouseId = wh.Id,
            StockItemId = sku.Id,
            Quantity = 10m
        });
        grRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        var custRes = await client.PostAsJsonAsync("/api/v1/sales/customers", new { Code = "C-01", Name = "Retail Corp", CreditLimit = 5000m, PaymentTerms = "NET30" });
        custRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var cust = await custRes.Content.ReadFromJsonAsync<IdDto>();

        var soRes = await client.PostAsJsonAsync("/api/v1/sales/orders", new
        {
            CustomerId = cust!.Id,
            WarehouseId = wh.Id,
            OrderDate = "2026-12-03",
            Currency = "USD",
            Lines = new[] { new { StockItemId = sku.Id, ItemLabel = "Industrial Bearing", Quantity = 4m, UnitPrice = 50m, DiscountPct = 0m } }
        });
        soRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var so = await soRes.Content.ReadFromJsonAsync<IdDto>();

        var confirmRes = await client.PostAsync($"/api/v1/sales/orders/{so!.Id}/confirm", null);
        confirmRes.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // Shipping before directed pick wave is posted must be blocked
        var blockedShip = await client.PostAsync($"/api/v1/sales/orders/{so.Id}/ship", null);
        blockedShip.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // Complete and post the auto-generated reservation pick wave
        var waves = await client.GetFromJsonAsync<List<PickWaveSummaryDto>>("/api/v1/inventory/picking");
        waves.ShouldNotBeNull();
        var wave = waves.First(w => w.WarehouseId == wh.Id);
        var waveDetails = await client.GetFromJsonAsync<PickWaveDetailsDto>($"/api/v1/inventory/picking/{wave.Id}");
        waveDetails.ShouldNotBeNull();
        foreach (var line in waveDetails.Lines)
        {
            var pickRes = await client.PutAsJsonAsync($"/api/v1/inventory/picking/lines/{line.Id}", new { PickedQuantity = line.SuggestedQuantity });
            pickRes.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }
        var postWaveRes = await client.PostAsync($"/api/v1/inventory/picking/{wave.Id}/post", null);
        postWaveRes.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var shipRes = await client.PostAsync($"/api/v1/sales/orders/{so.Id}/ship", null);
        shipRes.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // Phase 3: Manufacturing + Quality + Supply Chain
        var bomRes = await client.PostAsJsonAsync("/api/v1/manufacturing/boms", new
        {
            Code = "BOM-01",
            ProductStockItemId = sku.Id,
            ProductLabel = "Industrial Bearing",
            Lines = new[] { new { ComponentStockItemId = sku.Id, ComponentLabel = "Steel Ring", QtyRequired = 1m } }
        });
        bomRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var bom = await bomRes.Content.ReadFromJsonAsync<IdDto>();

        var moRes = await client.PostAsJsonAsync("/api/v1/manufacturing/orders", new
        {
            BomId = bom!.Id,
            WarehouseId = wh.Id,
            TargetQty = 5m
        });
        moRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        var qcRes = await client.PostAsJsonAsync("/api/v1/quality/inspections", new
        {
            StockItemId = sku.Id,
            ItemLabel = "Industrial Bearing",
            Stage = 1,
            ReferenceNumber = "GR-001",
            Result = 2,
            Notes = "Surface scratch"
        });
        qcRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        var carrierRes = await client.PostAsJsonAsync("/api/v1/supplychain/carriers", new { Name = "Ethio Cargo", ScacCode = "ETHC" });
        carrierRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var carrier = await carrierRes.Content.ReadFromJsonAsync<IdDto>();

        var trkRes = await client.PostAsJsonAsync("/api/v1/supplychain/shipments", new
        {
            TrackingNumber = "TRK-100",
            CarrierId = carrier!.Id,
            Origin = "Djibouti",
            Destination = "Addis Ababa",
            Eta = "2026-12-15",
            FreightCost = 200m,
            CustomsDuty = 50m,
            InsuranceCost = 25m
        });
        trkRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        // Phase 4: HR + Projects + Support + Assets
        var empRes = await client.PostAsJsonAsync("/api/v1/hr/employees", new
        {
            EmpCode = "EMP-01",
            FullName = "Abebe Bikila",
            Email = "abebe@erp.local",
            BaseMonthlySalary = 4000m,
            HireDate = "2026-01-01"
        });
        empRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        var prRes = await client.PostAsJsonAsync("/api/v1/hr/payroll/run", new
        {
            PeriodStart = "2026-12-01",
            PeriodEnd = "2026-12-31",
            TaxRate = 0.15m
        });
        prRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        var projRes = await client.PostAsJsonAsync("/api/v1/projects", new
        {
            Code = "PRJ-01",
            Name = "Plant Upgrade",
            Budget = 15000m,
            InitialMilestoneName = "Design",
            InitialMilestoneAmount = 5000m
        });
        projRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        var tktRes = await client.PostAsJsonAsync("/api/v1/support/tickets", new
        {
            CustomerName = "Retail Corp",
            Subject = "Invoice PDF export",
            Priority = 3
        });
        tktRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        var faRes = await client.PostAsJsonAsync("/api/v1/assets", new
        {
            AssetTag = "FA-01",
            Name = "CNC Router",
            Category = "Machinery",
            AcquisitionCost = 12000m,
            SalvageValue = 0m,
            UsefulLifeMonths = 60,
            AcquiredAt = "2026-01-01"
        });
        faRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        var depRes = await client.PostAsync("/api/v1/assets/depreciation/run", null);
        depRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        // Phase 5: Compliance + Analytics + Platform + Integrations
        var riskRes = await client.PostAsJsonAsync("/api/v1/compliance/risks", new
        {
            Title = "Unreconciled bank variance",
            Likelihood = 3,
            Impact = 4,
            MitigationPlan = "Daily reconciliation"
        });
        riskRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        var kpiRes = await client.PostAsJsonAsync("/api/v1/analytics/kpis", new
        {
            MetricKey = "monthly_revenue",
            Category = "Finance",
            Value = 125000m,
            Unit = "USD"
        });
        kpiRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        var wfRes = await client.PostAsJsonAsync("/api/v1/platform/workflows", new
        {
            Name = "Low Stock Alert",
            TriggerEvent = "erp.inventory.stock-level-low",
            ActionSummary = "Notify procurement"
        });
        wfRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        var painRes = await client.PostAsJsonAsync("/api/v1/integrations/banking/pain001", new
        {
            BankCode = "CBE-ET",
            BatchReference = "BATCH-202612-01",
            TotalAmount = 5000m,
            Currency = "USD"
        });
        painRes.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private sealed record IdDto(Guid Id);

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
