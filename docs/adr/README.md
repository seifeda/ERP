# Architecture Decision Records

| # | Title | Status |
|---|---|---|
| 0001 | Modular monolith on .NET 10 with schema-per-module | Accepted |
| 0002 | A `Contracts` project per module | Accepted |
| 0003 | In-house request dispatcher instead of MediatR | Accepted |
| 0004 | Interactive Server first, Interactive Auto later | Accepted |
| 0005 | Dev fallbacks for Kafka, Redis and the IdP | Accepted |
| 0006 | Multi-tenancy: `tenant_id` + EF filter + PostgreSQL RLS | Accepted |
| 0007 | Audit capture through the outbox | Accepted |

---

## ADR-0001 Modular monolith on .NET 10 with schema-per-module
**Context.** The source documents mandate a single deployable .NET 10 process with 14 strictly isolated modules.
**Decision.** One solution. Each module = `Domain`, `Application`, `Infrastructure`, `UI` (+ `Contracts`, ADR-0002).
Each module has its own `DbContext` mapped to its own PostgreSQL schema and its own `outbox_messages` / `inbox_messages`.
Cross-schema FKs and joins are forbidden; architecture tests enforce project-reference rules.
**Consequences.** Modules can later be extracted into services by swapping the in-process bus for Kafka-only and Contracts for HTTP clients.

## ADR-0002 A `Contracts` project per module
**Context.** "Modules communicate synchronously via public in-process contracts." If those contracts lived in `Application`, other modules would see internal commands and handlers.
**Decision.** `ERP.Modules.{X}.Contracts` holds integration events and public query interfaces only; it depends on `ERP.SharedKernel` alone.
A module may reference another module's Contracts project and nothing else.

## ADR-0003 In-house request dispatcher instead of MediatR
**Context.** MediatR ≥ 13 requires a commercial licence. We need only request/response dispatch with a validation pipeline.
**Decision.** `IRequest<TResponse>`, `ICommand`, `IQuery<T>`, `IRequestHandler<,>` in SharedKernel; `Dispatcher` in BuildingBlocks
runs FluentValidation validators, emits an `Activity` per request, and returns `Result` failures instead of throwing.

## ADR-0004 Interactive Server first, Interactive Auto later
**Context.** Interactive Auto runs components in WebAssembly after first load; such components cannot call application services in-process and need an HTTP client per module.
**Decision.** Phase 0–5 pages use Interactive Server, calling the application layer through `ISender` (a fresh DI scope per call).
The SignalR Redis backplane and shared Data Protection keys are wired so the host scales horizontally. Phase 6 moves data-heavy grids to Auto using the already-published `/api/v1` endpoints.

## ADR-0005 Dev fallbacks for Kafka, Redis and the IdP
**Context.** Docker is not available on every workstation.
**Decision.** `Messaging:Transport` = `InProcess` | `Kafka`; `Cache:Provider` = `Memory` | `Redis`; `Authentication:Mode` = `Development` | `Oidc`.
Production configuration (and the Helm chart) must set Kafka, Redis and Oidc; the host refuses to start in `Production` with development auth.

## ADR-0006 Multi-tenancy: `tenant_id` + EF filter + PostgreSQL RLS
**Decision.** Every business table has `tenant_id uuid not null`. EF Core applies a global query filter and stamps `tenant_id` on insert.
A connection interceptor runs `set_config('app.tenant_id', …)` on every opened connection, and migrations enable `FORCE ROW LEVEL SECURITY`
with a `tenant_isolation` policy, so a missing filter in hand-written SQL still cannot leak data.

## ADR-0007 Audit capture through the outbox
**Context.** 100 % of financial, inventory and security mutations need actor, timestamp and before/after state. The Compliance module owns `compliance.audit_logs`, but no module may write to another schema.
**Decision.** `ModuleDbContext` turns every change to an `IAuditable` entity into an `AuditEventRecorded` integration event written to the module's outbox in the same transaction. Compliance consumes and stores them in a monthly-partitioned, append-only table (Phase 5).
