using System.Net;
using System.Net.Http.Json;
using ERP.Modules.Finance.Application.Accounts;
using ERP.Modules.Finance.Application.Controls;
using ERP.Modules.Finance.Application.Invoices;
using ERP.Modules.Finance.Domain.Invoices;
using ERP.Modules.Inventory.Application.Stock;
using ERP.Modules.Procurement.Application.Orders;
using ERP.Modules.Procurement.Application.Requisitions;
using ERP.Modules.Procurement.Domain.Orders;
using ERP.Modules.Sales.Application.Commercial;
using ERP.Modules.Sales.Application.Orders;
using ERP.Modules.Sales.Domain.Commercial;
using Shouldly;
using Xunit;

namespace ERP.IntegrationTests;

public sealed class Stage2CommercialAndFinanceTests(ErpWebFactory factory) : IClassFixture<ErpWebFactory>
{
    private sealed record IdDto(Guid Id);

    [Fact]
    public async Task FinanceControls_TaxBudgetVarianceAndFx_WorkEndToEnd()
    {
        var maker = factory.CreateClient();
        maker.DefaultRequestHeaders.Add("X-Dev-User", "fin-maker-s2");
        var checker = factory.CreateClient();
        checker.DefaultRequestHeaders.Add("X-Dev-User", "fin-checker-s2");

        // 1. Tax Engine
        var taxCode = $"VAT{Guid.NewGuid():N}"[..8].ToUpperInvariant();
        var createTax = await maker.PostAsJsonAsync("/api/v1/finance/tax-codes", new
        {
            Code = taxCode,
            Name = "Standard VAT 15%",
            RatePercent = 15m,
            Scope = 3
        });
        createTax.StatusCode.ShouldBe(HttpStatusCode.Created);

        var calc = await maker.GetFromJsonAsync<TaxCalculationDto>($"/api/v1/finance/tax-codes/{taxCode}/calculate?netAmount=200");
        calc.ShouldNotBeNull();
        calc.TaxAmount.ShouldBe(30m);
        calc.GrossAmount.ShouldBe(230m);

        // 2. Budget vs Actuals
        await maker.PostAsJsonAsync("/api/v1/finance/accounts/seed-standard", new { Currency = "USD" });
        var accounts = await maker.GetFromJsonAsync<List<AccountDto>>("/api/v1/finance/accounts");
        accounts.ShouldNotBeNull();
        var cash = accounts.First(a => a.Code == "1010");
        var expense = accounts.First(a => a.Code == "5200");

        var jeRes = await maker.PostAsJsonAsync("/api/v1/finance/journals", new
        {
            EntryDate = "2026-12-10",
            Reference = "BUDGET-ACT-01",
            Description = "Operating expense for budget test",
            Currency = "USD",
            Lines = new[]
            {
                new { AccountId = expense.Id, Debit = 1200m, Credit = 0m, Description = "Dr expense" },
                new { AccountId = cash.Id, Debit = 0m, Credit = 1200m, Description = "Cr cash" }
            },
            PostImmediately = false
        });
        jeRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var je = await jeRes.Content.ReadFromJsonAsync<IdDto>();
        (await checker.PostAsync($"/api/v1/finance/journals/{je!.Id}/post", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var budgetRes = await maker.PostAsJsonAsync("/api/v1/finance/budgets", new
        {
            FiscalYear = 2026,
            AccountId = expense.Id,
            BudgetAmount = 5000m,
            CostCenterCode = "OPS"
        });
        budgetRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        var varianceList = await maker.GetFromJsonAsync<List<BudgetVarianceDto>>("/api/v1/finance/budgets/variance?fiscalYear=2026");
        varianceList.ShouldNotBeNull();
        var row = varianceList.Single(b => b.AccountId == expense.Id && b.CostCenterCode == "OPS");
        row.BudgetAmount.ShouldBe(5000m);
        row.ActualAmount.ShouldBeGreaterThanOrEqualTo(1200m);
        row.Variance.ShouldBe(row.BudgetAmount - row.ActualAmount);

        // 3. Multi-Currency FX
        var fxRes = await maker.PostAsJsonAsync("/api/v1/finance/fx-rates", new
        {
            FromCurrency = "USD",
            ToCurrency = "ETB",
            EffectiveDate = "2026-12-01",
            Rate = 125.5m
        });
        fxRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        var conv = await maker.GetFromJsonAsync<CurrencyConversionDto>("/api/v1/finance/fx-rates/convert?from=USD&to=ETB&amount=100&asOfDate=2026-12-10");
        conv.ShouldNotBeNull();
        conv.ConvertedAmount.ShouldBe(12550m);
    }

    [Fact]
    public async Task ProcurementRequisitionToPoAndAutoApOnMatchedInvoice_WorkEndToEnd()
    {
        var buyer = factory.CreateClient();
        buyer.DefaultRequestHeaders.Add("X-Dev-User", "buyer-s2");
        var approver = factory.CreateClient();
        approver.DefaultRequestHeaders.Add("X-Dev-User", "approver-s2");

        var whRes = await buyer.PostAsJsonAsync("/api/v1/inventory/warehouses", new { Code = $"WH-S2-{Guid.NewGuid():N}"[..12], Name = "Stage 2 WH", Address = "Addis" });
        var wh = await whRes.Content.ReadFromJsonAsync<IdDto>();
        var skuRes = await buyer.PostAsJsonAsync("/api/v1/inventory/items", new { Sku = $"SKU-S2-{Guid.NewGuid():N}"[..12], Name = "Hydraulic Valve", Uom = "EA", ReorderPoint = 2m });
        var sku = await skuRes.Content.ReadFromJsonAsync<IdDto>();
        var vendorRes = await buyer.PostAsJsonAsync("/api/v1/procurement/vendors", new { Code = $"V-S2-{Guid.NewGuid():N}"[..12], Name = "Valve Corp S2" });
        var vendor = await vendorRes.Content.ReadFromJsonAsync<IdDto>();

        // Create Requisition
        var reqRes = await buyer.PostAsJsonAsync("/api/v1/procurement/requisitions", new
        {
            Department = "Maintenance",
            NeededByDate = "2026-12-30",
            Justification = "Preventive overhaul",
            Lines = new[] { new { StockItemId = sku!.Id, ItemLabel = "Hydraulic Valve", Quantity = 4m, EstimatedUnitPrice = 50m } }
        });
        reqRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var req = await reqRes.Content.ReadFromJsonAsync<PurchaseRequisitionDto>();
        req.ShouldNotBeNull();

        // Maker-checker blocks buyer self-approval
        (await buyer.PostAsync($"/api/v1/procurement/requisitions/{req.Id}/approve", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        // Approver approves
        (await approver.PostAsync($"/api/v1/procurement/requisitions/{req.Id}/approve", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // Convert to PO
        var convRes = await buyer.PostAsJsonAsync($"/api/v1/procurement/requisitions/{req.Id}/convert", new { VendorId = vendor!.Id, Currency = "USD" });
        convRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var po = await convRes.Content.ReadFromJsonAsync<PurchaseOrderDto>();
        po.ShouldNotBeNull();

        // Approver approves PO
        (await approver.PostAsync($"/api/v1/procurement/orders/{po.Id}/approve", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // Receive 4 units
        (await buyer.PostAsJsonAsync("/api/v1/procurement/receipts", new
        {
            PurchaseOrderId = po.Id,
            WarehouseId = wh!.Id,
            StockItemId = sku.Id,
            Quantity = 4m
        })).StatusCode.ShouldBe(HttpStatusCode.Created);

        // Record matching Supplier Invoice -> should auto-post AP Invoice in Finance!
        var invNumber = $"VINV-AP-{Guid.NewGuid():N}"[..16];
        var siRes = await buyer.PostAsJsonAsync("/api/v1/procurement/invoices", new
        {
            PurchaseOrderId = po.Id,
            InvoiceNumber = invNumber,
            InvoiceDate = "2026-12-14",
            Lines = new[] { new { PurchaseOrderLineId = po.Lines[0].Id, Quantity = 4m, UnitPrice = 50m } }
        });
        siRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var si = await siRes.Content.ReadFromJsonAsync<SupplierInvoiceDto>();
        si.ShouldNotBeNull();
        si.MatchStatus.ShouldBe(SupplierInvoiceMatchStatus.Matched);

        var apInvoices = await buyer.GetFromJsonAsync<List<InvoiceDto>>($"/api/v1/finance/invoices?type={(int)InvoiceType.Payable}");
        apInvoices.ShouldNotBeNull();
        apInvoices.ShouldContain(i => i.PartyName == "Valve Corp S2" && i.TotalAmount == 200m && i.Notes != null && i.Notes.Contains(invNumber, StringComparison.Ordinal));
    }

    [Fact]
    public async Task SalesQuoteToOrderAutoArOnShipAndRmaCreditMemo_WorkEndToEnd()
    {
        var client = factory.CreateClient();

        var whRes = await client.PostAsJsonAsync("/api/v1/inventory/warehouses", new { Code = $"WH-SL-{Guid.NewGuid():N}"[..12], Name = "Sales WH S2", Address = "Addis" });
        var wh = await whRes.Content.ReadFromJsonAsync<IdDto>();
        var skuRes = await client.PostAsJsonAsync("/api/v1/inventory/items", new { Sku = $"SKU-SL-{Guid.NewGuid():N}"[..12], Name = "Solar Panel", Uom = "EA", ReorderPoint = 2m });
        var sku = await skuRes.Content.ReadFromJsonAsync<IdDto>();
        (await client.PostAsJsonAsync("/api/v1/inventory/adjustments", new { StockItemId = sku!.Id, WarehouseId = wh!.Id, QuantityDelta = 20m, Reference = "INIT-S2" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var custRes = await client.PostAsJsonAsync("/api/v1/sales/customers", new { Code = $"C-S2-{Guid.NewGuid():N}"[..12], Name = "SunPower Buyer", CreditLimit = 10000m, PaymentTerms = "NET30" });
        var cust = await custRes.Content.ReadFromJsonAsync<IdDto>();

        // 1. Create Quotation with 10% discount (5 * 100 * 0.9 = 450)
        var qRes = await client.PostAsJsonAsync("/api/v1/sales/quotations", new
        {
            CustomerId = cust!.Id,
            WarehouseId = wh.Id,
            ValidUntil = "2026-12-31",
            Currency = "USD",
            Lines = new[] { new { StockItemId = sku.Id, ItemLabel = "Solar Panel", Quantity = 5m, UnitPrice = 100m, DiscountPct = 10m } }
        });
        qRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var quote = await qRes.Content.ReadFromJsonAsync<SalesQuotationDto>();
        quote.ShouldNotBeNull();
        quote.TotalAmount.ShouldBe(450m);

        // 2. Convert Quote -> Sales Order
        var soRes = await client.PostAsync($"/api/v1/sales/quotations/{quote.Id}/convert", null);
        soRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var so = await soRes.Content.ReadFromJsonAsync<SalesOrderDto>();
        so.ShouldNotBeNull();
        so.TotalAmount.ShouldBe(450m);

        // 3. Confirm SO -> Pick & Post Pick Wave -> Ship SO (auto-generates AR invoice!)
        (await client.PostAsync($"/api/v1/sales/orders/{so.Id}/confirm", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var waves = await client.GetFromJsonAsync<List<PickWaveSummaryDto>>("/api/v1/inventory/picking");
        var wave = waves!.First(w => w.Reference == so.OrderNumber);
        var details = await client.GetFromJsonAsync<PickWaveDetailsDto>($"/api/v1/inventory/picking/{wave.Id}");
        foreach (var line in details!.Lines)
        {
            (await client.PutAsJsonAsync($"/api/v1/inventory/picking/lines/{line.Id}", new { PickedQuantity = line.SuggestedQuantity })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }
        (await client.PostAsync($"/api/v1/inventory/picking/{wave.Id}/post", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await client.PostAsync($"/api/v1/sales/orders/{so.Id}/ship", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // Verify Auto-AR Invoice in Finance
        var arInvoices = await client.GetFromJsonAsync<List<InvoiceDto>>($"/api/v1/finance/invoices?type={(int)InvoiceType.Receivable}");
        arInvoices.ShouldNotBeNull();
        arInvoices.ShouldContain(i => i.PartyName == "SunPower Buyer" && i.TotalAmount == 450m && i.Notes != null && i.Notes.Contains(so.OrderNumber, StringComparison.Ordinal));

        // 4. RMA & Credit Memo
        var rmaRes = await client.PostAsJsonAsync("/api/v1/sales/rmas", new
        {
            SalesOrderId = so.Id,
            Reason = "1 panel cracked in transit",
            CreditAmount = 90m
        });
        rmaRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var rma = await rmaRes.Content.ReadFromJsonAsync<RmaDto>();
        rma.ShouldNotBeNull();

        var approveRma = await client.PostAsync($"/api/v1/sales/rmas/{rma.Id}/approve", null);
        approveRma.StatusCode.ShouldBe(HttpStatusCode.OK);
        var credited = await approveRma.Content.ReadFromJsonAsync<RmaDto>();
        credited.ShouldNotBeNull();
        credited.Status.ShouldBe(RmaStatus.Credited);
        credited.FinanceCreditInvoiceId.ShouldNotBeNull();
    }
}
