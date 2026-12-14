# ERP Development Roadmap

> Source documents (in the repository root, `docs/source/`):
> *ERP Architecture & Development Documentation*, *ERP System Design & Architecture Documentation*,
> *ERP Database Schema, API & Event Reference*, *ERP Functional & Non-Functional Requirements Specification*,
> *ERP DevOps, CI/CD, Kubernetes & Observability Runbook*.

## 1. What the documentation asks for

| Area | Requirement (summarised) |
|---|---|
| Architecture | **Modular monolith** on **.NET 10**. 14 business modules, each with its own Domain / Application / Infrastructure / UI projects and its **own PostgreSQL schema**. No cross-module DB joins or foreign keys. |
| Communication | Sync: public in-process contracts. Async: **Kafka** domain events via **Transactional Outbox**, idempotent **Inbox** consumers, topics `erp.{module}.{event}`, DLQs, schema registry. Sagas for long-running flows. |
| UI | **Blazor** (Interactive Auto), component-driven, dense data grids, forms and dashboards. |
| Data | PostgreSQL 16+, schema-per-module, JSONB for extensible attributes, partitioned audit tables, **RLS by `tenant_id`**, optimistic concurrency via `xmin`, financial tables append-only and balanced. |
| Cache / state | **Redis**: cache-aside with TTLs + event-driven invalidation, SignalR backplane, Data Protection keys, distributed locks, idempotency keys, rate limiting. |
| Security | OIDC / OAuth 2.0, fine-grained permission RBAC per module/action, SoD, multi-company isolation, 100 % audit of financial / inventory / security mutations (actor, timestamp, before/after). |
| NFRs | p95 < 200 ms for cached master-data reads, async batch jobs (payroll, MRP, depreciation), 99.9 % uptime, PITR, zero-downtime deploys. |
| DevOps | Docker multi-stage non-root image, GitHub Actions (build `-warnaserror`, NetArchTest, unit, Testcontainers integration), Trivy scan, GHCR, Helm + ArgoCD, K8s HPA 3–15, OTel → Prometheus / Loki / Tempo / Grafana with defined alerts. |
| Integrations | Dedicated **Integrations** module as anti-corruption layer (ISO 20022 banking, tax, 3PL) with Polly resilience, mTLS, PGP, Vault. |

The 14 modules: HR & Payroll, Finance & Accounting, Procurement, Sales & Orders, Inventory & Warehousing,
Manufacturing, Projects, Support, Assets, Supply Chain, Quality, Compliance & Risk, Reporting & Analytics,
AI / Automation / Platform — plus the cross-cutting **Integrations** ACL and an **Identity & Administration** capability
(tenants, companies, users, roles) that every module depends on.

## 2. Gaps and decisions taken (see `docs/adr/`)

| Topic | Gap in the docs | Decision |
|---|---|---|
| Module contracts | Docs show 4 projects per module but require "public contracts". | Add a 5th, dependency-free `*.Contracts` project per module (integration events + public query interfaces). Other modules may reference **only** Contracts. (ADR-0002) |
| Mediator | Docs mention MediatR, which is now commercially licensed. | Small in-house dispatcher in `ERP.SharedKernel` + `ERP.BuildingBlocks` (commands, queries, validation pipeline). (ADR-0003) |
| Render mode | "Interactive Auto" needs every page to work over HTTP from WASM. | Start with **Interactive Server** (Redis backplane-ready); move heavy pages to Auto once module HTTP clients exist. (ADR-0004) |
| Local infra | Docker is not installed on the current workstation. | Every backing service has a dev fallback: in-process event bus instead of Kafka, in-memory cache instead of Redis, development auth instead of OIDC. PostgreSQL is mandatory (local PG 18 or `docker compose`). (ADR-0005) |
| Identity | No IdP named. | Keycloak in `docker-compose` for dev; any OIDC provider in prod. |
| Design | Not covered. | Impeccable "Operate" mode guidance → `PRODUCT.md`, `DESIGN.md`, `ERP.UI` design system. |

## 3. Phase plan

Each phase ends with: green CI, architecture tests passing, module unit + integration tests, updated docs, a tagged release.

```mermaid
flowchart LR
  P0["Phase 0<br/>Foundation"] --> P1["Phase 1<br/>Core platform + Finance"]
  P1 --> P2["Phase 2<br/>Supply side"]
  P2 --> P3["Phase 3<br/>Operations"]
  P1 --> P4["Phase 4<br/>People and services"]
  P3 --> P5["Phase 5<br/>Governance, insight, AI"]
  P4 --> P5
  P5 --> P6["Phase 6<br/>Production hardening"]
```

### Phase 0 — Foundation *(in progress → done in this iteration)*
- Repository, branching strategy, conventions, CI workflow, Dependabot, PR/issue templates.
- Solution skeleton, central package management, analyzers, `-warnaserror`.
- `ERP.SharedKernel`: entities, aggregate roots, `Result`/`Error`, CQRS abstractions, integration events, tenant/user abstractions.
- `ERP.BuildingBlocks`: dispatcher + validation, `ModuleDbContext` (schema, tenant filter, RLS session variable, xmin concurrency, audit capture, outbox/inbox), outbox relay, Kafka + in-process bus, cache, PostgreSQL advisory locks, permission-based authorization, dev auth, OIDC, ProblemDetails, OpenTelemetry + Serilog, health checks, rate limiting.
- `ERP.UI` design system (tokens, shell, table, forms, badges, empty/loading states) following `DESIGN.md`.
- `ERP.Host` composition root with module discovery.
- Architecture tests (NetArchTest), Dockerfile, `docker-compose` (PostgreSQL, Redis, Kafka KRaft, Keycloak, Grafana LGTM).

### Phase 1 — Core platform + Finance (GL core)
Finance is first because seven other modules post into the General Ledger.
- **Finance — GL core** *(started in this iteration)*: Chart of Accounts tree, fiscal years/periods with close control, journal entries (draft → posted → reversed) with balance + open-period + postable-account rules, DB-level append-only and balance triggers, trial balance, `JournalPosted` / `FiscalPeriodClosed` events.
- Identity & Administration: tenants, companies, users, roles, permission catalogue, Keycloak realm, SoD rule storage.
- Finance — AP/AR invoices, payments, multi-currency revaluation, bank reconciliation, P&L / balance sheet.

### Phase 2 — Supply side
Inventory (items, warehouses, bins, lots, movements, reservations) → Procurement (vendors, requisitions, RFQ, PO, receipts, 3-way match) → Sales (customers, quotes, orders, credit check, RMA). First **saga**: Sales Order → Stock Reservation → Shipment → AR invoice.

### Phase 3 — Operations
Manufacturing (BOM, routings, MRP as background job, production orders), Quality (plans, inspections, NCR, CAPA, auto-quarantine), Supply Chain (forecasts, shipments, carriers, landed cost to inventory valuation), Integrations ACL (carriers/3PL).

### Phase 4 — People and services
HR & Payroll (employees, org tree, timesheets, leave, payroll runs → GL), Projects (WBS, allocations, expenses, milestone billing), Support (tickets, SLA engine, KB, field dispatch), Assets (register, depreciation job → GL, maintenance).

### Phase 5 — Governance, insight, AI
Compliance (immutable partitioned audit log consumer, risk register, SoD evaluation), Analytics (CQRS read models from Kafka, KPI dashboards, scheduled exports), Platform (workflow engine, webhooks, OCR invoice extraction, copilot), Banking ACL (ISO 20022 pain.001 / camt.053).

### Phase 6 — Production hardening
Helm chart + ArgoCD, HPA, ExternalSecrets, Grafana dashboards + alert rules, load tests against NFRs, PITR drills, pen-test, Interactive Auto migration for heavy pages.

## 4. Module delivery checklist (Definition of Done)

1. Domain model with invariants and unit tests (≥ 80 % domain coverage).
2. Commands/queries with validators; permissions declared in `{Module}Permissions`.
3. `DbContext` mapped to its schema; migration with RLS policies; outbox/inbox tables.
4. Minimal API endpoints under `/api/v1/{module}` with OpenAPI metadata and ProblemDetails errors.
5. Integration events in `*.Contracts`, published through the outbox.
6. Blazor pages built only from `ERP.UI` components; empty, loading, error states; keyboard reachable.
7. Integration tests (Testcontainers) for the main flow.
8. Architecture tests still pass; docs (`docs/modules/{module}.md`) updated.

## 5. Current status

| Phase | Status |
|---|---|
| 0 Foundation | Done |
| 1 Finance (GL, AP/AR, Statements, Bank Reconciliation) | Implemented |
| 1 Identity & Admin (Tenants, Users, Roles) | Implemented |
| 2 Supply Side (Inventory, Procurement, Sales & Order Fulfillment) | Implemented |
| 3 Operations (Manufacturing, Quality & NCR/CAPA, Supply Chain & Landed Cost) | Implemented |
| 4 People & Services (HR & Payroll, Projects, Support, Assets) | Implemented |
| 5 Governance, Analytics & AI (Compliance, Analytics, Platform, Banking ACL) | Implemented |
| 6 Production Hardening (Helm, ArgoCD, HPA, Prometheus/Grafana, Runbooks) | Implemented |

### HR module delivery status
The existing HR work was a basic employee/leave/payroll slice. The HRM request is being delivered in the smaller business phases in `docs/modules/hr.md`. Phase 1 adds the tenant-scoped organization master, effective-dated organization tree/history, grades, positions, APIs, chart UI, organization-directory contract, and migration. Phase 2 adds employee profiles, assignment/compensation history, profile records, termination/transfer flows, permissions, events, UI, and migration. Phases 3–4 add leave balances, attendance, shifts, overtime, time-clock event capture, flexible-work tracking, and initial absence trends. Phase 5 adds recruitment requests through hiring and onboarding tasks. Maker-checker approvals, binary document storage, as-of org-chart queries, external careers and time-clock adapters, and full PostgreSQL handler/integration coverage remain follow-up work.
