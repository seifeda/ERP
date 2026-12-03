# Engineering Standards

## Solution layout

```
src/
  ERP.SharedKernel/          domain primitives, Result, CQRS + messaging abstractions (no framework deps)
  ERP.BuildingBlocks/        infrastructure: EF base context, outbox/inbox, Kafka, cache, auth, web, telemetry
  ERP.UI/                    design system (Razor class library) — tokens, shell, components
  ERP.Host/                  composition root: Blazor host, API, auth, module registration
  Modules/{Module}/
    ERP.Modules.{Module}.Domain          aggregates, value objects, invariants. No EF, no ASP.NET.
    ERP.Modules.{Module}.Application     commands, queries, validators, handlers, I{Module}DbContext
    ERP.Modules.{Module}.Contracts       integration events + public query interfaces
    ERP.Modules.{Module}.Infrastructure  DbContext, EF config, migrations, endpoints, {Module}Module : IModule
    ERP.Modules.{Module}.UI              Blazor pages/components for the module
tests/
  ERP.ArchitectureTests/     NetArchTest rules
  Modules/{Module}/...Tests  unit tests (domain + handlers)
  ERP.IntegrationTests/      Testcontainers PostgreSQL + WebApplicationFactory
```

### Allowed references
| From | May reference |
|---|---|
| Domain | SharedKernel |
| Application | own Domain, own Contracts, SharedKernel, other modules' **Contracts** |
| Contracts | SharedKernel |
| Infrastructure | own Application/Domain/Contracts, BuildingBlocks |
| UI | own Application/Contracts, ERP.UI, BuildingBlocks (for `ISender` only) |
| Host | every module's Infrastructure + UI, BuildingBlocks, ERP.UI |

These rules are enforced by `tests/ERP.ArchitectureTests`.

## C# conventions
- `net10.0`, nullable enabled, `TreatWarningsAsErrors`, latest analyzers (`AnalysisLevel=latest-recommended`).
- File-scoped namespaces, one public type per file, `sealed` by default, primary constructors for DI.
- Aggregates expose behaviour, not setters. Invariants return `Result` failures (expected business errors) — exceptions are for bugs.
- IDs are `Guid` v7 (`Guid.CreateVersion7()`), money is `decimal(19,4)`, dates are `DateOnly` for business dates and `DateTimeOffset` (UTC) for instants.
- Commands are named imperatively (`PostJournalEntry`), events in past tense (`JournalPosted`).
- Every command/query has one handler in the same folder: `Feature/Feature.cs` (request + response), `FeatureValidator.cs`, `FeatureHandler.cs`.
- Async all the way, pass `CancellationToken` to every I/O call.
- No `static` mutable state, no service locator outside composition code.

## Persistence
- Table and column names are `snake_case` (EFCore.NamingConventions); one schema per module.
- Every business table: `id uuid pk`, `tenant_id uuid not null`, `created_at/by`, `updated_at/by`; aggregates have `xmin` concurrency.
- Migrations live in the module's Infrastructure project, are additive and backwards compatible (expand → migrate → contract) to allow rolling deploys.
- New tables with `tenant_id` must call `migrationBuilder.EnableTenantRowLevelSecurity(schema, table)`.

## API
- Minimal APIs under `/api/v1/{module}`; every endpoint declares a permission policy, `WithName`, `WithSummary`, typed results.
- Errors are RFC 9457 ProblemDetails produced from `Result` errors (`Validation` → 400, `NotFound` → 404, `Conflict` → 409, `Forbidden` → 403).
- State-changing endpoints accept an `Idempotency-Key` header (Phase 1+).

## Events
- Topic `erp.{module}.{event-name}` (kebab-case). Payload = the Contracts record serialised as JSON; `EventId`, `OccurredAt`, `TenantId` always present.
- Events are immutable once published; breaking changes get a new event name (`...V2`).
- Consumers derive from `IntegrationEventHandler<TEvent>` and are idempotent via the inbox.

## Testing
- Domain: pure unit tests, no mocks needed.
- Handlers: EF InMemory or Testcontainers; never mock `DbContext`.
- Integration: `ERP.IntegrationTests` (skips automatically when Docker is unavailable locally; always runs in CI).
- Test names: `Method_State_ExpectedResult`.

## Security
- No secrets in the repository. Local overrides go in `appsettings.Local.json` or user-secrets (both git-ignored).
- Every endpoint and page requires a permission; `AllowAnonymous` only for health and static assets.
- Log no personal data or secrets; Serilog destructuring is configured to mask `Password`, `Secret`, `Token` properties.
