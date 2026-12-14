using System.Net;
using System.Net.Http.Json;
using ERP.Modules.Identity.Application.Roles;
using ERP.Modules.Identity.Application.Tenants;
using ERP.Modules.Identity.Application.Users;
using ERP.Modules.Procurement.Application.Orders;
using ERP.Modules.Procurement.Domain.Orders;
using Shouldly;
using Xunit;

namespace ERP.IntegrationTests;

public sealed class Stage1GovernanceAndProcurementTests(ErpWebFactory factory) : IClassFixture<ErpWebFactory>
{
    private static readonly string[] FinanceOnlyModules = ["Finance", "Identity"];
    private static readonly string[] AllModules = ["*"];
    private static readonly string[] ApproverPermissions = ["procurement.orders.read", "procurement.orders.approve"];

    private sealed record IdDto(Guid Id);

    [Fact]
    public async Task TenantModuleEntitlements_BlocksDisabledModules_AllowsEnabledAndIdentity()
    {
        var adminClient = factory.CreateClient();

        // Provision a new tenant
        var createTenant = await adminClient.PostAsJsonAsync("/api/v1/identity/tenants", new
        {
            Code = $"fin-only-{Guid.NewGuid():N}"[..16],
            Name = "Finance Only Org",
            BaseCurrency = "USD",
            MakerCheckerEnabled = true
        });
        createTenant.StatusCode.ShouldBe(HttpStatusCode.Created);
        var tenant = await createTenant.Content.ReadFromJsonAsync<TenantDto>();
        tenant.ShouldNotBeNull();

        // Restrict tenant to Finance + Identity only
        var configRes = await adminClient.PutAsJsonAsync($"/api/v1/identity/tenants/{tenant.Id}/config", new
        {
            MakerCheckerEnabled = true,
            EnabledModules = FinanceOnlyModules
        });
        configRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        // Act as that tenant
        var tenantClient = factory.CreateClient();
        tenantClient.DefaultRequestHeaders.Add("X-Dev-Tenant", tenant.Id.ToString());
        tenantClient.DefaultRequestHeaders.Add("X-Dev-Tenant-Code", tenant.Code);

        // Enabled module (Finance) works
        var finRes = await tenantClient.GetAsync("/api/v1/finance/accounts");
        finRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        // Identity always works
        var idRes = await tenantClient.GetAsync("/api/v1/identity/tenants");
        idRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        // Disabled modules (Procurement, HR) are blocked with 403
        var procRes = await tenantClient.GetAsync("/api/v1/procurement/vendors");
        procRes.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var hrRes = await tenantClient.GetAsync("/api/v1/hr/employees");
        hrRes.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Rbac_CreateRoleAndAssignToUser_PersistsRoleAssignment()
    {
        var client = factory.CreateClient();

        var roleRes = await client.PostAsJsonAsync("/api/v1/identity/roles", new
        {
            Name = $"PO Approver {Guid.NewGuid():N}"[..20],
            Description = "Approves purchase orders",
            Permissions = ApproverPermissions
        });
        roleRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var role = await roleRes.Content.ReadFromJsonAsync<RoleDto>();
        role.ShouldNotBeNull();

        var userRes = await client.PostAsJsonAsync("/api/v1/identity/users", new
        {
            Email = $"approver-{Guid.NewGuid():N}@erp.local",
            DisplayName = "Selam Approver"
        });
        userRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var user = await userRes.Content.ReadFromJsonAsync<UserDto>();
        user.ShouldNotBeNull();

        var assignRes = await client.PostAsJsonAsync($"/api/v1/identity/users/{user.Id}/roles", new { RoleId = role.Id });
        assignRes.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var users = await client.GetFromJsonAsync<List<UserDto>>("/api/v1/identity/users");
        users.ShouldNotBeNull();
        var updated = users.Single(u => u.Id == user.Id);
        updated.Roles.ShouldContain(role.Name);
    }

    [Fact]
    public async Task MakerChecker_BlocksSelfApproval_AndAllowsSecondUser_AcrossFinanceProcurementHr()
    {
        var makerClient = factory.CreateClient();
        makerClient.DefaultRequestHeaders.Add("X-Dev-User", "maker-user");

        var checkerClient = factory.CreateClient();
        checkerClient.DefaultRequestHeaders.Add("X-Dev-User", "checker-user");

        // 1. Finance: Journal Posting
        await makerClient.PostAsJsonAsync("/api/v1/finance/accounts/seed-standard", new { Currency = "USD" });
        var accounts = await makerClient.GetFromJsonAsync<List<ERP.Modules.Finance.Application.Accounts.AccountDto>>("/api/v1/finance/accounts");
        accounts.ShouldNotBeNull();
        var cash = accounts.First(a => a.Code == "1010");
        var sales = accounts.First(a => a.Code == "4010");

        var jeRes = await makerClient.PostAsJsonAsync("/api/v1/finance/journals", new
        {
            EntryDate = "2026-12-10",
            Reference = "MC-JE-01",
            Description = "Maker-checker test journal",
            Currency = "USD",
            Lines = new[]
            {
                new { AccountId = cash.Id, Debit = 100m, Credit = 0m, Description = "Dr cash" },
                new { AccountId = sales.Id, Debit = 0m, Credit = 100m, Description = "Cr sales" }
            },
            PostImmediately = false
        });
        jeRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var je = await jeRes.Content.ReadFromJsonAsync<IdDto>();

        var selfPost = await makerClient.PostAsync($"/api/v1/finance/journals/{je!.Id}/post", null);
        selfPost.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var checkerPost = await checkerClient.PostAsync($"/api/v1/finance/journals/{je.Id}/post", null);
        checkerPost.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // 2. Procurement: PO Approval
        var vendorRes = await makerClient.PostAsJsonAsync("/api/v1/procurement/vendors", new { Code = $"V-MC-{Guid.NewGuid():N}"[..12], Name = "MC Vendor" });
        vendorRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var vendor = await vendorRes.Content.ReadFromJsonAsync<IdDto>();

        var skuRes = await makerClient.PostAsJsonAsync("/api/v1/inventory/items", new { Sku = $"SKU-MC-{Guid.NewGuid():N}"[..12], Name = "Bolt", Uom = "EA", ReorderPoint = 2m });
        skuRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var sku = await skuRes.Content.ReadFromJsonAsync<IdDto>();

        var poRes = await makerClient.PostAsJsonAsync("/api/v1/procurement/orders", new
        {
            VendorId = vendor!.Id,
            OrderDate = "2026-12-10",
            Currency = "USD",
            Lines = new[] { new { StockItemId = sku!.Id, ItemLabel = "Bolt", Quantity = 5m, UnitPrice = 10m } },
            ApproveImmediately = false
        });
        poRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var po = await poRes.Content.ReadFromJsonAsync<IdDto>();

        var selfApprovePo = await makerClient.PostAsync($"/api/v1/procurement/orders/{po!.Id}/approve", null);
        selfApprovePo.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var checkerApprovePo = await checkerClient.PostAsync($"/api/v1/procurement/orders/{po.Id}/approve", null);
        checkerApprovePo.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // 3. HR: Leave Approval
        var empRes = await makerClient.PostAsJsonAsync("/api/v1/hr/employees", new
        {
            EmpCode = $"EMP-MC-{Guid.NewGuid():N}"[..12],
            FullName = "Dawit Test",
            Email = $"dawit-{Guid.NewGuid():N}@erp.local",
            BaseMonthlySalary = 3000m,
            HireDate = "2026-01-01"
        });
        empRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var emp = await empRes.Content.ReadFromJsonAsync<IdDto>();

        var leaveRes = await makerClient.PostAsJsonAsync("/api/v1/hr/leaves", new
        {
            EmployeeId = emp!.Id,
            LeaveType = "Annual",
            StartDate = "2026-12-20",
            EndDate = "2026-12-22"
        });
        leaveRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var leave = await leaveRes.Content.ReadFromJsonAsync<IdDto>();

        var selfApproveLeave = await makerClient.PostAsync($"/api/v1/hr/leaves/{leave!.Id}/approve", null);
        selfApproveLeave.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var checkerApproveLeave = await checkerClient.PostAsync($"/api/v1/hr/leaves/{leave.Id}/approve", null);
        checkerApproveLeave.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task MakerCheckerDisabled_AllowsSelfApproval()
    {
        var adminClient = factory.CreateClient();
        var createTenant = await adminClient.PostAsJsonAsync("/api/v1/identity/tenants", new
        {
            Code = $"no-mc-{Guid.NewGuid():N}"[..16],
            Name = "Single Operator Org",
            BaseCurrency = "USD",
            MakerCheckerEnabled = false
        });
        createTenant.StatusCode.ShouldBe(HttpStatusCode.Created);
        var tenant = await createTenant.Content.ReadFromJsonAsync<TenantDto>();
        tenant.ShouldNotBeNull();

        var cfg = await adminClient.PutAsJsonAsync($"/api/v1/identity/tenants/{tenant.Id}/config", new
        {
            MakerCheckerEnabled = false,
            EnabledModules = AllModules
        });
        cfg.StatusCode.ShouldBe(HttpStatusCode.OK);

        var soloClient = factory.CreateClient();
        soloClient.DefaultRequestHeaders.Add("X-Dev-Tenant", tenant.Id.ToString());
        soloClient.DefaultRequestHeaders.Add("X-Dev-User", "solo-user");

        var vendorRes = await soloClient.PostAsJsonAsync("/api/v1/procurement/vendors", new { Code = "V-SOLO", Name = "Solo Vendor" });
        vendorRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var vendor = await vendorRes.Content.ReadFromJsonAsync<IdDto>();

        var skuRes = await soloClient.PostAsJsonAsync("/api/v1/inventory/items", new { Sku = "SKU-SOLO", Name = "Nut", Uom = "EA", ReorderPoint = 1m });
        skuRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var sku = await skuRes.Content.ReadFromJsonAsync<IdDto>();

        var poRes = await soloClient.PostAsJsonAsync("/api/v1/procurement/orders", new
        {
            VendorId = vendor!.Id,
            OrderDate = "2026-12-10",
            Currency = "USD",
            Lines = new[] { new { StockItemId = sku!.Id, ItemLabel = "Nut", Quantity = 2m, UnitPrice = 5m } },
            ApproveImmediately = false
        });
        poRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var po = await poRes.Content.ReadFromJsonAsync<IdDto>();

        var selfApprove = await soloClient.PostAsync($"/api/v1/procurement/orders/{po!.Id}/approve", null);
        selfApprove.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task ProcurementThreeWayMatch_DetectsMatchedAndExceptionInvoices()
    {
        var client = factory.CreateClient();

        var whRes = await client.PostAsJsonAsync("/api/v1/inventory/warehouses", new { Code = $"WH-3W-{Guid.NewGuid():N}"[..12], Name = "3-Way Warehouse", Address = "Addis" });
        whRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var wh = await whRes.Content.ReadFromJsonAsync<IdDto>();

        var skuRes = await client.PostAsJsonAsync("/api/v1/inventory/items", new { Sku = $"SKU-3W-{Guid.NewGuid():N}"[..12], Name = "Motor", Uom = "EA", ReorderPoint = 2m });
        skuRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var sku = await skuRes.Content.ReadFromJsonAsync<IdDto>();

        var vendorRes = await client.PostAsJsonAsync("/api/v1/procurement/vendors", new { Code = $"V-3W-{Guid.NewGuid():N}"[..12], Name = "Motor Supplier" });
        vendorRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var vendor = await vendorRes.Content.ReadFromJsonAsync<IdDto>();

        var poRes = await client.PostAsJsonAsync("/api/v1/procurement/orders", new
        {
            VendorId = vendor!.Id,
            OrderDate = "2026-12-10",
            Currency = "USD",
            Lines = new[] { new { StockItemId = sku!.Id, ItemLabel = "Motor", Quantity = 10m, UnitPrice = 25m } },
            ApproveImmediately = true
        });
        poRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var po = await poRes.Content.ReadFromJsonAsync<PurchaseOrderDto>();
        po.ShouldNotBeNull();
        var poLineId = po.Lines[0].Id;

        // Receive 6 of 10 units
        var grRes = await client.PostAsJsonAsync("/api/v1/procurement/receipts", new
        {
            PurchaseOrderId = po.Id,
            WarehouseId = wh!.Id,
            StockItemId = sku.Id,
            Quantity = 6m
        });
        grRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        // Invoice 1: Matches received qty (6) and PO price (25.00) -> Matched
        var matchedRes = await client.PostAsJsonAsync("/api/v1/procurement/invoices", new
        {
            PurchaseOrderId = po.Id,
            InvoiceNumber = $"VINV-OK-{Guid.NewGuid():N}"[..16],
            InvoiceDate = "2026-12-11",
            Lines = new[] { new { PurchaseOrderLineId = poLineId, Quantity = 6m, UnitPrice = 25m } }
        });
        matchedRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var matched = await matchedRes.Content.ReadFromJsonAsync<SupplierInvoiceDto>();
        matched.ShouldNotBeNull();
        matched.MatchStatus.ShouldBe(SupplierInvoiceMatchStatus.Matched);
        matched.Lines[0].IsMatched.ShouldBeTrue();

        // Invoice 2: Exceeds remaining received qty (0 available) and has price variance (30 vs 25) -> Exception
        var exRes = await client.PostAsJsonAsync("/api/v1/procurement/invoices", new
        {
            PurchaseOrderId = po.Id,
            InvoiceNumber = $"VINV-EX-{Guid.NewGuid():N}"[..16],
            InvoiceDate = "2026-12-11",
            Lines = new[] { new { PurchaseOrderLineId = poLineId, Quantity = 4m, UnitPrice = 30m } }
        });
        exRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var exceptionInv = await exRes.Content.ReadFromJsonAsync<SupplierInvoiceDto>();
        exceptionInv.ShouldNotBeNull();
        exceptionInv.MatchStatus.ShouldBe(SupplierInvoiceMatchStatus.Exception);
        exceptionInv.Lines[0].IsMatched.ShouldBeFalse();

        var allInvoices = await client.GetFromJsonAsync<List<SupplierInvoiceDto>>("/api/v1/procurement/invoices");
        allInvoices.ShouldNotBeNull();
        allInvoices.ShouldContain(x => x.Id == matched.Id);
        allInvoices.ShouldContain(x => x.Id == exceptionInv.Id);
    }
}
