# ERP feature coverage roadmap

Reviewed against [ERP Research's ERP software feature list](https://www.erpresearch.com/en-us/erp-software-features) and updated on 14 December 2026 for **`v2.0.0` (Stages 1–5 complete, 16 modules, 55 passing tests)**.

## Current implementation (`v2.0.0`)

| ERP area | Current code coverage | Remaining optional enhancements |
| --- | --- | --- |
| Identity & Governance | Multi-tenant isolation (RLS), RBAC users/roles/permissions catalog, per-tenant module entitlements (`TenantModuleMiddleware` + dynamic sidebar filtering), Maker-Checker dual control across Finance/Procurement/HR, Dev persona switcher | External SSO/IdP production tenant provisioning automation |
| Finance and accounting | Chart of Accounts, GL, double-entry journals (Maker-Checker), fiscal periods with 5-item close checklist, AP/AR invoices & payments, CSV bank statement import with deduplication & ranked match suggestions, Tax Engine (`TaxCode`), Budgets vs. GL Actuals variance, Multi-Currency FX rates & conversion, cross-module `IFinancePostingContract` | Multi-entity consolidation, revenue recognition schedules |
| Procurement | Vendors, purchase requisitions (Maker-Checker approval → PO conversion), purchase orders (Maker-Checker), goods receipts (with serial capture), 3-way match `SupplierInvoice` with automatic Finance AP posting on match | RFQ vendor bidding comparison, blanket POs, supplier portal |
| Sales and CRM | Customers with credit limits, CRM contacts & weighted opportunity pipeline, Quotations (with line discounts → SO conversion), sales orders gated by directed pick waves, automatic Finance AR invoice on shipment, RMA / customer returns with automatic Finance Credit Memo posting | Tiered volume pricing matrix, full CRM email/activity history |
| Inventory and warehouse | Warehouses, scannable barcodes, stock balances/reservations, lot expiration tracking with FEFO reservation, quantity & serial-aware cycle counts, serial capture across procurement/production/adjustments, RFID EPC lookup, directed pick waves linked to sales order reservations, reorder-point replenishment, inter-warehouse transfers (`InTransit` → `Received`), Weighted-Average inventory valuation | Hardware reader SDK integrations, FIFO lot-layer costing, supplier lead-time planning |
| Manufacturing | Work centers, Bills of Materials (BOMs), production orders (with serial capture), live BOM-vs-Inventory MRP explosion, automatic component backflushing on completion, shop-floor labor & machine hour logs | Finite capacity scheduling, Engineering Change Orders (ECO), subcontracting |
| Projects | Projects, milestones, WBS tasks, billable resource time entries, and Time & Materials billing posting directly to Finance AR | Gantt dependency chart, portfolio profitability analytics |
| HR & Payroll | Organization hierarchy, units, grades, positions (`IOrganizationDirectory`), employee profiles/history/compensation/contracts/disciplinary, leave balances & Maker-Checker approvals, shift patterns/swaps, overtime, flexible work, self-service clock-in/out, recruitment & offer-to-employee onboarding, payroll runs, performance appraisals, L&D training enrollments, benefits administration | Country-specific tax/payroll localization, workforce analytics |
| Support | Tickets with SLA tracking & escalation, searchable Knowledge Base articles, product warranty registry, and field service technician dispatch | Omnichannel email/chat intake, automated SLA breach workflow rules |
| Assets | Fixed asset register, monthly straight-line depreciation, preventive maintenance work orders, and asset disposal with gain/loss calculation | Declining-balance depreciation, fleet/GIS tracking |
| Supply chain | Carriers, shipments with freight/customs/insurance landed cost fields, per-unit landed cost allocation calculation, and supplier performance scorecards (OTD %, Quality %, composite score) | Statistical demand forecasting, trade/customs compliance |
| Quality | Incoming/in-process/final inspections, automatic NCR & CAPA opening on failure, reusable inspection plans/checklists, automatic Inventory `QUARANTINE` bin movement on failure, equipment calibration tracking with overdue alerts | SPC control charts, controlled audit document signing |
| Compliance | Risk register, SoD rule definitions, live SoD conflict evaluator (`/api/v1/compliance/sod/evaluate`), and searchable immutable audit trail (`compliance.audit_logs`) | Automated Kafka audit consumer, privacy/DSAR & incident workflows |
| Analytics | Executive KPI snapshots, min/max KPI threshold alert rules & live evaluation, and RFC-4180 CSV export (`/api/v1/analytics/kpis/export.csv`) | Self-service BI report builder, Excel/PDF exports, predictive models |
| Platform and integrations | Event-triggered deduplicated workflow tasks with execution history, outbound webhook subscriptions with HMAC-SHA256 signing & delivery logs, cross-module document attachment registry, ISO 20022 outbound `pain.001` & inbound idempotent `camt.053` banking endpoints | Conditional multi-step approval workflows, Polly HTTP retry worker, GenAI copilot drawer |

## Completed Stages (`v2.0.0`)

1. **Stage 1 (`b9b326d`)** — RBAC UI, Maker-Checker enforcement, per-tenant module entitlements middleware + nav filtering, and Procurement 3-way match completion.
2. **Stage 2 (`2cbeb4c`)** — Finance Tax/Budgets/FX & posting contract, Procurement Requisitions → PO & auto-AP, Sales Quotations → SO, RMA Credit Memos & auto-AR on shipment.
3. **Stage 3 (`effecf5`)** — Inventory transfers & Weighted-Avg valuation, Manufacturing MRP/backflushing/shop-floor logs, Quality inspection plans/auto-quarantine/calibration, Supply Chain landed cost allocation & supplier scorecards.
4. **Stage 4 (`b146935`)** — HR Performance/L&D/Benefits, Projects WBS tasks/time/AR billing, Support KB/warranties/field service dispatch, Assets maintenance work orders & disposal.
5. **Stage 5 (`29bfb37`)** — Compliance live SoD evaluator & immutable audit trail, Analytics KPI alerts & CSV export, Platform HMAC-SHA256 webhooks & document attachments, Integrations ISO 20022 `camt.053`.

Country-specific payroll, tax, privacy, and trade compliance rules should be configured for each operating jurisdiction before production deployment.
