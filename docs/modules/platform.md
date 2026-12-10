# Platform workflows

Workflow definitions can match an ERP outbox topic such as `erp.inventory.stock-level-low`. The configured action text is used as the title of a follow-up task. When the outbox relay sees a matching event, it creates one task per workflow and source event. Replayed messages do not create duplicates.

Tasks and their source event IDs are tenant scoped. Users with `platform.workflows.read` can see workflow definitions and the latest 100 triggered tasks at `/platform/automation`. Users with `platform.workflows.write` can mark open tasks complete. Matching is exact against either the full topic or the topic without the `erp.` prefix. Audit events are excluded to prevent recursive workflows.

For PostgreSQL, apply `src/Modules/Platform/ERP.Modules.Platform.Infrastructure/Persistence/Migrations/001_workflow_executions.sql` after the `platform` schema exists. InMemory development databases create the table through EF `EnsureCreated`.

This is the first executable workflow action. Conditional rules, approval chains, task assignment and external notifications are not implemented yet. Webhook subscriptions remain configuration only.
