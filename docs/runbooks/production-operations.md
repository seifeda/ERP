# Production Operations Runbook

## 1. Pre-Deployment Checklist
- `Database:Provider` = `PostgreSQL` (with streaming read-replica for `analytics` queries).
- `Cache:Provider` = `Redis` (enables Redis cache-aside, SignalR backplane, and shared ASP.NET Data Protection keys).
- `Messaging:Transport` = `Kafka` (3-broker KRaft cluster, `erp.{module}.{event}` topics).
- `Authentication:Mode` = `Oidc` (`ERP.Host` refuses to start in `Production` with `Development` auth).
- All secrets stored in Vault / External Secrets Operator (`deploy/helm/erp/templates/externalsecret.yaml`).

## 2. Zero-Downtime Rolling Deployments & Migrations
1. Migrations follow **expand → migrate → contract** so N-1 pods remain compatible during rolling updates (`maxUnavailable: 0`).
2. New tables with `tenant_id` must enable PostgreSQL Row-Level Security (`EnableTenantRowLevelSecurity`).
3. Verify `/health/live` and `/health/ready` after ArgoCD sync (`deploy/argocd/erp-application.yaml`).

## 3. PostgreSQL Point-in-Time Recovery (PITR) Drill
1. Take base backup + WAL archiving (`pg_basebackup` / managed cloud PITR).
2. Restore to an isolated staging instance targeting a specific `recovery_target_time`.
3. Verify `finance.journal_entries` debit/credit balance and `outbox_messages` consistency before sign-off.

## 4. Incident Response & Alerts
Alert rules are defined in `deploy/observability/prometheus-alerts.yaml`:
- **ErpHighHttp5xxRate (> 1%):** Inspect Grafana Loki logs filtered by `TraceId`, `Module`, and `TenantId`, and roll back via ArgoCD if caused by a recent release.
- **ErpHighApiLatencyP95 (> 500ms):** Check PostgreSQL slow queries (> 200ms) and Redis hit/miss ratio.
- **ErpOutboxBacklogHigh (> 1000) / ErpKafkaConsumerLagHigh:** Verify Kafka broker health and `OutboxRelayService` pod logs.
