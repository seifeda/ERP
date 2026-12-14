using System.Net;
using System.Net.Http.Json;
using ERP.Modules.Analytics.Application.Metrics;
using ERP.Modules.Compliance.Application.Governance;
using ERP.Modules.Integrations.Infrastructure;
using ERP.Modules.Platform.Application.Automation;
using Shouldly;
using Xunit;

namespace ERP.IntegrationTests;

public sealed class Stage5ComplianceAnalyticsPlatformIntegrationsTests(ErpWebFactory factory) : IClassFixture<ErpWebFactory>
{
    private static readonly string[] ConflictingRoles = ["PO Creator", "PO Approver"];
    private static readonly string[] SafeRoles = ["PO Creator"];

    private sealed record IdDto(Guid Id);

    [Fact]
    public async Task ComplianceSodEvaluationAndImmutableAuditTrail_WorkEndToEnd()
    {
        var client = factory.CreateClient();

        (await client.PostAsJsonAsync("/api/v1/compliance/sod-rules", new
        {
            RoleA = "PO Creator",
            RoleB = "PO Approver",
            ConflictDescription = "Same user cannot both create and approve POs"
        })).StatusCode.ShouldBe(HttpStatusCode.Created);

        var conflictRes = await client.PostAsJsonAsync("/api/v1/compliance/sod/evaluate", new { AssignedRoles = ConflictingRoles });
        conflictRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var conflict = await conflictRes.Content.ReadFromJsonAsync<SodEvaluationDto>();
        conflict.ShouldNotBeNull();
        conflict.HasConflicts.ShouldBeTrue();
        conflict.Conflicts.Count.ShouldBeGreaterThan(0);

        var safeRes = await client.PostAsJsonAsync("/api/v1/compliance/sod/evaluate", new { AssignedRoles = SafeRoles });
        var safe = await safeRes.Content.ReadFromJsonAsync<SodEvaluationDto>();
        safe!.HasConflicts.ShouldBeFalse();

        // Immutable Audit Log
        (await client.PostAsJsonAsync("/api/v1/compliance/audit-logs", new
        {
            Module = "Finance",
            Action = "PeriodClosed",
            EntityReference = "2026-12",
            Details = "Closed with 5/5 checklist items attested"
        })).StatusCode.ShouldBe(HttpStatusCode.Created);

        var logs = await client.GetFromJsonAsync<List<AuditLogDto>>("/api/v1/compliance/audit-logs?search=PeriodClosed");
        logs!.Count.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task AnalyticsAlertsAndCsvExport_WorkEndToEnd()
    {
        var client = factory.CreateClient();

        var metricKey = $"cash_reserve_{Guid.NewGuid():N}"[..20];
        (await client.PostAsJsonAsync("/api/v1/analytics/kpis", new
        {
            MetricKey = metricKey,
            Category = "Treasury",
            Value = 45000m,
            Unit = "USD"
        })).StatusCode.ShouldBe(HttpStatusCode.Created);

        (await client.PostAsJsonAsync("/api/v1/analytics/alerts", new
        {
            MetricKey = metricKey,
            MinThreshold = 50000m,
            MaxThreshold = (decimal?)null,
            Severity = "Critical"
        })).StatusCode.ShouldBe(HttpStatusCode.Created);

        var triggered = await client.GetFromJsonAsync<List<TriggeredKpiAlertDto>>("/api/v1/analytics/alerts/evaluate");
        triggered.ShouldNotBeNull();
        triggered.ShouldContain(a => a.MetricKey == metricKey && a.LatestValue == 45000m);

        var csvRes = await client.GetAsync("/api/v1/analytics/kpis/export.csv");
        csvRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var csv = await csvRes.Content.ReadAsStringAsync();
        csv.ShouldContain("MetricKey,Category,Value,Unit,CapturedAt");
        csv.ShouldContain(metricKey);
    }

    [Fact]
    public async Task PlatformHmacWebhooksAttachmentsAndIntegrationsCamt053_WorkEndToEnd()
    {
        var client = factory.CreateClient();

        // Platform: Webhook + HMAC signed delivery
        var hook = await (await client.PostAsJsonAsync("/api/v1/platform/webhooks", new
        {
            EventType = "erp.sales.order-shipped",
            TargetUrl = "https://hooks.example.com/erp"
        })).Content.ReadFromJsonAsync<IdDto>();

        var dispatchRes = await client.PostAsJsonAsync($"/api/v1/platform/webhooks/{hook!.Id}/dispatch-test", new
        {
            PayloadJson = "{\"orderNumber\":\"SO-202612-0001\"}",
            SigningSecret = "top-secret-key"
        });
        dispatchRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var delivery = await dispatchRes.Content.ReadFromJsonAsync<WebhookDeliveryDto>();
        delivery.ShouldNotBeNull();
        delivery.HmacSignature.ShouldStartWith("sha256=");
        delivery.HmacSignature.Length.ShouldBe("sha256=".Length + 64);

        // Platform: Document Attachment
        var entityId = Guid.NewGuid();
        var attRes = await client.PostAsJsonAsync("/api/v1/platform/attachments", new
        {
            Module = "Procurement",
            EntityId = entityId,
            FileName = "vendor-invoice-001.pdf",
            ContentType = "application/pdf",
            StorageKey = "s3://erp/vendor-invoice-001.pdf",
            SizeBytes = 42000L
        });
        attRes.StatusCode.ShouldBe(HttpStatusCode.Created);

        var atts = await client.GetFromJsonAsync<List<DocumentAttachmentDto>>($"/api/v1/platform/attachments?module=Procurement&entityId={entityId}");
        atts!.Count.ShouldBe(1);

        // Integrations: Inbound camt.053 bank statement ingestion (idempotent)
        var stmtRef = $"STMT-{Guid.NewGuid():N}"[..14];
        var camtRes = await client.PostAsJsonAsync("/api/v1/integrations/banking/camt053", new
        {
            BankCode = "CBE-ET",
            StatementReference = stmtRef,
            Entries = new[]
            {
                new { ValueDate = "2026-12-14", Amount = 1200m, Currency = "USD", Reference = "AR-001" },
                new { ValueDate = "2026-12-14", Amount = -350m, Currency = "USD", Reference = "AP-002" }
            }
        });
        camtRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var camt = await camtRes.Content.ReadFromJsonAsync<Camt053IngestResultDto>();
        camt.ShouldNotBeNull();
        camt.EntriesAccepted.ShouldBe(2);
        camt.TotalAmount.ShouldBe(850m);
    }
}
