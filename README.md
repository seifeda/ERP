# Enterprise ERP Platform

A .NET 10 Modular Monolith ERP built with Blazor, PostgreSQL (schema-per-module + Row-Level Security), Redis, Apache Kafka (Transactional Outbox / Inbox), and OpenTelemetry.

## Architecture & Documentation
- [Development Roadmap](docs/ROADMAP.md)
- [Architecture Decision Records](docs/adr/README.md)
- [Engineering Standards](docs/standards/engineering-standards.md)
- [Git Workflow & Branching](docs/standards/git-workflow.md)
- [Product Context](PRODUCT.md) & [Design System (Ledger / Impeccable)](DESIGN.md)

## Quick Start (Local Development)

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (`10.0.x`)
- PostgreSQL 16+ (or Docker Compose for full PostgreSQL + Redis + Kafka + Grafana LGTM stack)

### Build & Test
```powershell
dotnet restore
dotnet build --no-restore
dotnet test --no-build
```

### Run with Docker Compose (full backing stack)
```powershell
docker compose -f deploy/docker-compose.yml up -d
dotnet run --project src/ERP.Host
```

### Run without Docker (dev fallbacks)
Set `Database:Provider=InMemory` (or point `ConnectionStrings:Database` to a local PostgreSQL instance) and use the default `InProcess` messaging, `Memory` cache, and `Development` auth settings in `appsettings.Development.json`:
```powershell
dotnet run --project src/ERP.Host
```
The app starts on `https://localhost:7050` / `http://localhost:5050` with OpenAPI & Scalar UI at `/scalar/v1`.
