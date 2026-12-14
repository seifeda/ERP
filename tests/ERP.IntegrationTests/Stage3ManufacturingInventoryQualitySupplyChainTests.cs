using System.Net;
using System.Net.Http.Json;
using ERP.Modules.Inventory.Application.Stock;
using ERP.Modules.Inventory.Domain.Stock;
using ERP.Modules.Manufacturing.Application.Production;
using ERP.Modules.Quality.Application.Inspections;
using ERP.Modules.SupplyChain.Application.Logistics;
using Shouldly;
using Xunit;

namespace ERP.IntegrationTests;

public sealed class Stage3ManufacturingInventoryQualitySupplyChainTests(ErpWebFactory factory) : IClassFixture<ErpWebFactory>
{
    private sealed record IdDto(Guid Id);

    [Fact]
    public async Task InventoryTransfersAndWeightedAvgValuation_WorkEndToEnd()
    {
        var client = factory.CreateClient();

        var whA = await (await client.PostAsJsonAsync("/api/v1/inventory/warehouses", new { Code = $"WHA-{Guid.NewGuid():N}"[..10], Name = "WH A", Address = "Addis" })).Content.ReadFromJsonAsync<IdDto>();
        var whB = await (await client.PostAsJsonAsync("/api/v1/inventory/warehouses", new { Code = $"WHB-{Guid.NewGuid():N}"[..10], Name = "WH B", Address = "Adama" })).Content.ReadFromJsonAsync<IdDto>();
        var sku = await (await client.PostAsJsonAsync("/api/v1/inventory/items", new { Sku = $"TR-{Guid.NewGuid():N}"[..10], Name = "Copper Wire", Uom = "M", ReorderPoint = 2m })).Content.ReadFromJsonAsync<IdDto>();

        (await client.PostAsJsonAsync("/api/v1/inventory/adjustments", new { StockItemId = sku!.Id, WarehouseId = whA!.Id, QuantityDelta = 10m, Reference = "INIT-TR" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // Dispatch inter-warehouse transfer
        var trRes = await client.PostAsJsonAsync("/api/v1/inventory/transfers", new
        {
            StockItemId = sku.Id,
            FromWarehouseId = whA.Id,
            ToWarehouseId = whB!.Id,
            Quantity = 4m
        });
        trRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var tr = await trRes.Content.ReadFromJsonAsync<StockTransferDto>();
        tr.ShouldNotBeNull();
        tr.Status.ShouldBe(StockTransferStatus.InTransit);

        // Receive transfer
        (await client.PostAsync($"/api/v1/inventory/transfers/{tr.Id}/receive", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var transfers = await client.GetFromJsonAsync<List<StockTransferDto>>("/api/v1/inventory/transfers");
        transfers!.Single(x => x.Id == tr.Id).Status.ShouldBe(StockTransferStatus.Received);

        // Weighted-average valuation: 10 @ 20 + 10 @ 30 => avg 25.00
        (await client.PostAsJsonAsync("/api/v1/inventory/valuation/cost", new { StockItemId = sku.Id, IncomingQuantity = 10m, IncomingUnitCost = 20m, Currency = "USD" })).StatusCode.ShouldBe(HttpStatusCode.OK);
        var valRes = await client.PostAsJsonAsync("/api/v1/inventory/valuation/cost", new { StockItemId = sku.Id, IncomingQuantity = 10m, IncomingUnitCost = 30m, Currency = "USD" });
        valRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var val = await valRes.Content.ReadFromJsonAsync<InventoryValuationDto>();
        val.ShouldNotBeNull();
        val.WeightedAvgUnitCost.ShouldBe(25m);
        val.OnHandQuantity.ShouldBe(10m);
        val.TotalValue.ShouldBe(250m);
    }

    [Fact]
    public async Task ManufacturingMrpBackflushingAndShopFloor_WorkEndToEnd()
    {
        var client = factory.CreateClient();

        var wh = await (await client.PostAsJsonAsync("/api/v1/inventory/warehouses", new { Code = $"WHM-{Guid.NewGuid():N}"[..10], Name = "Plant WH", Address = "Hawassa" })).Content.ReadFromJsonAsync<IdDto>();
        var comp = await (await client.PostAsJsonAsync("/api/v1/inventory/items", new { Sku = $"CMP-{Guid.NewGuid():N}"[..10], Name = "Steel Plate", Uom = "EA", ReorderPoint = 2m })).Content.ReadFromJsonAsync<IdDto>();
        var prod = await (await client.PostAsJsonAsync("/api/v1/inventory/items", new { Sku = $"PRD-{Guid.NewGuid():N}"[..10], Name = "Gearbox", Uom = "EA", ReorderPoint = 1m })).Content.ReadFromJsonAsync<IdDto>();

        (await client.PostAsJsonAsync("/api/v1/inventory/adjustments", new { StockItemId = comp!.Id, WarehouseId = wh!.Id, QuantityDelta = 6m, Reference = "INIT-CMP" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var bomRes = await client.PostAsJsonAsync("/api/v1/manufacturing/boms", new
        {
            Code = $"BOM-{Guid.NewGuid():N}"[..10],
            ProductStockItemId = prod!.Id,
            ProductLabel = "Gearbox",
            Lines = new[] { new { ComponentStockItemId = comp.Id, ComponentLabel = "Steel Plate", QtyRequired = 2m } }
        });
        bomRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var bom = await bomRes.Content.ReadFromJsonAsync<IdDto>();

        // 1. MRP for 5 Gearboxes needs 10 Steel Plates; 6 on hand => shortage of 4
        var mrp = await client.GetFromJsonAsync<MrpPlanDto>($"/api/v1/manufacturing/mrp?bomId={bom!.Id}&demandQty=5&warehouseId={wh.Id}");
        mrp.ShouldNotBeNull();
        mrp.CanFulfillFromStock.ShouldBeFalse();
        mrp.Requirements[0].RequiredQty.ShouldBe(10m);
        mrp.Requirements[0].OnHandQty.ShouldBe(6m);
        mrp.Requirements[0].ShortageQty.ShouldBe(4m);

        // 2. Production order for 2 Gearboxes -> release -> log shop floor -> complete (backflushes 4 Steel Plates!)
        var mo = await (await client.PostAsJsonAsync("/api/v1/manufacturing/orders", new { BomId = bom.Id, WarehouseId = wh.Id, TargetQty = 2m })).Content.ReadFromJsonAsync<IdDto>();
        (await client.PostAsync($"/api/v1/manufacturing/orders/{mo!.Id}/release", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var sfRes = await client.PostAsJsonAsync("/api/v1/manufacturing/shop-floor", new
        {
            ProductionOrderId = mo.Id,
            OperatorName = "Kebede",
            LaborHours = 2.5m,
            MachineHours = 1.5m,
            Notes = "Assembly run 1"
        });
        sfRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        (await client.PostAsJsonAsync($"/api/v1/manufacturing/orders/{mo.Id}/complete", new { CompletedQty = 2m, ScrapQty = 0m, BackflushComponents = true })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // Re-run MRP for 1 Gearbox (needs 2 plates): remaining on-hand should now be 2 (6 - 4 backflushed)!
        var mrpAfter = await client.GetFromJsonAsync<MrpPlanDto>($"/api/v1/manufacturing/mrp?bomId={bom.Id}&demandQty=1&warehouseId={wh.Id}");
        mrpAfter!.Requirements[0].OnHandQty.ShouldBe(2m);
        mrpAfter.CanFulfillFromStock.ShouldBeTrue();
    }

    [Fact]
    public async Task QualityPlansCalibrationAutoQuarantineAndSupplyChainScorecards_WorkEndToEnd()
    {
        var client = factory.CreateClient();

        // Quality Plan & Calibration
        var planRes = await client.PostAsJsonAsync("/api/v1/quality/plans", new
        {
            Code = $"IP-{Guid.NewGuid():N}"[..10],
            Name = "Incoming Torque Spec",
            Stage = 1,
            ChecklistCriteria = "Torque 25Nm +/- 2%"
        });
        planRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        var calRes = await client.PostAsJsonAsync("/api/v1/quality/calibrations", new
        {
            EquipmentCode = $"CAL-{Guid.NewGuid():N}"[..10],
            EquipmentName = "Torque Wrench #1",
            LastCalibratedDate = "2026-06-01",
            NextDueDate = "2027-06-01",
            CertificateNumber = "CERT-99"
        });
        calRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        // Auto-Quarantine on failed inspection
        var wh = await (await client.PostAsJsonAsync("/api/v1/inventory/warehouses", new { Code = $"WHQ-{Guid.NewGuid():N}"[..10], Name = "QC WH", Address = "Addis" })).Content.ReadFromJsonAsync<IdDto>();
        var sku = await (await client.PostAsJsonAsync("/api/v1/inventory/items", new { Sku = $"QCI-{Guid.NewGuid():N}"[..10], Name = "Bearing QC", Uom = "EA", ReorderPoint = 1m })).Content.ReadFromJsonAsync<IdDto>();
        (await client.PostAsJsonAsync("/api/v1/inventory/adjustments", new { StockItemId = sku!.Id, WarehouseId = wh!.Id, QuantityDelta = 5m, Reference = "RCV-QC" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var failQc = await client.PostAsJsonAsync("/api/v1/quality/inspections", new
        {
            StockItemId = sku.Id,
            ItemLabel = "Bearing QC",
            Stage = 1,
            ReferenceNumber = "GR-QC-1",
            Result = 2,
            Notes = "Cracked race",
            WarehouseId = wh.Id,
            QuarantineQuantity = 3m
        });
        failQc.StatusCode.ShouldBe(HttpStatusCode.Created);

        // Supply Chain: Landed Cost Allocation & Supplier Scorecard
        var carrier = await (await client.PostAsJsonAsync("/api/v1/supplychain/carriers", new { Name = "Red Sea Freight", ScacCode = $"RS{Guid.NewGuid():N}"[..6].ToUpperInvariant() })).Content.ReadFromJsonAsync<IdDto>();
        var shipment = await (await client.PostAsJsonAsync("/api/v1/supplychain/shipments", new
        {
            TrackingNumber = $"TRK-{Guid.NewGuid():N}"[..12],
            CarrierId = carrier!.Id,
            Origin = "Djibouti",
            Destination = "Addis",
            Eta = "2026-12-20",
            FreightCost = 300m,
            CustomsDuty = 100m,
            InsuranceCost = 50m
        })).Content.ReadFromJsonAsync<IdDto>();

        var landed = await client.GetFromJsonAsync<LandedCostAllocationDto>($"/api/v1/supplychain/shipments/{shipment!.Id}/landed-cost?units=100");
        landed.ShouldNotBeNull();
        landed.TotalLandedCost.ShouldBe(450m);
        landed.LandedCostPerUnit.ShouldBe(4.5m);

        var scRes = await client.PostAsJsonAsync("/api/v1/supplychain/scorecards", new
        {
            VendorCode = "V-01",
            VendorName = "Steel Co",
            PeriodLabel = "2026-Q4",
            OnTimeDeliveryPct = 92m,
            QualityPassRatePct = 96m,
            AverageLeadTimeDays = 5
        });
        scRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var sc = await scRes.Content.ReadFromJsonAsync<SupplierScorecardDto>();
        sc.ShouldNotBeNull();
        sc.CompositeScore.ShouldBe(94m);
    }
}
