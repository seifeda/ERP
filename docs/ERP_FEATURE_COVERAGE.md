# ERP feature coverage roadmap

Reviewed against [ERP Research's ERP software feature list](https://www.erpresearch.com/en-us/erp-software-features) on 7 December 2026. This is a code-level coverage snapshot, not a claim of complete ERP parity.

## Current implementation

| ERP area | Current code coverage | Main gaps from the reference list |
| --- | --- | --- |
| Finance and accounting | General ledger, journals, accounts, basic AP/AR and reports; bank statement CSV import with duplicate detection, ranked payment suggestions and a period-close checklist | Multi-entity consolidation, revenue recognition, tax engine and broader audit controls |
| Procurement | Supplier and purchase order workflows exist | Sourcing/contract lifecycle, supplier portal, 3-way match, punch-out and spend analytics |
| Sales and CRM | Customers and order lifecycle; this update adds contacts, opportunities, stage workflow and weighted pipeline | Quotes, pricing/commissions, returns/refunds, credit workflow and full CRM activity history |
| Inventory and warehouse | Items with optional scannable barcodes, warehouses, stock transactions/reservations, lot expiration tracking with FEFO reservation, quantity and serial-aware cycle counts, serial capture across procurement/production/adjustments, EPC assignment and RFID lookup, directed pick waves linked to sales order reservations, and a reorder point replenishment dashboard | Hardware SDK integrations, supplier lead-time planning and consignment |
| Manufacturing | Bills of material and production/work orders | MRP, finite scheduling, shop-floor capture, engineering changes, subcontracting and process manufacturing |
| Projects | Project and task foundations | Gantt/WBS, resource planning, time/expense capture, project billing, portfolio and profitability analytics |
| HR | Employee/org, recruiting/onboarding, leave and assigned-shift self-service attendance | Payroll, benefits, performance, learning and workforce analytics |
| Support | Support module foundations and case workflow | Omnichannel, SLA automation, knowledge base, customer self-service, warranty and field service |
| Assets | Asset records and maintenance foundations | Depreciation, lifecycle costing, preventive schedules, calibration, fleet/GIS and spare-parts planning |
| Supply chain | Supplier/logistics foundations | Demand planning, transport management, shipment visibility, DRP, landed cost and trade compliance |
| Quality | Quality records and inspection foundations | CAPA, SPC, calibration, supplier quality and controlled audit documents |
| Compliance | Policies, controls and audit foundations | Privacy workflows, segregation-of-duties analysis, incident management and export/sanctions screening |
| Analytics | KPI recording and dashboard/report foundations | Self-service BI, scheduled delivery, alerts, data lakehouse and predictive/AI models |
| Platform and integrations | Tenancy, permissions, APIs, integrations and event-triggered workflow tasks with an execution history | Workflow conditions/approvals, broad connector catalog, outbound webhook delivery, low-code extensions, offline mobile and GenAI assistance |

## Delivery order

1. Sales CRM contacts and opportunity pipeline — implemented in the preceding update.
2. Platform workflow triggers now create deduplicated follow-up tasks from outbox events, with an execution history. Conditions and approval steps remain follow-up work.
3. Finance supports statement CSV import, ranked payment suggestions and a checklist that blocks period close until completion. Next: entity consolidation, revenue recognition and a tax engine.
4. Inventory lot expiration tracking, FEFO reservation, barcode lookup, quantity and serial-aware cycle counts, serial capture, RFID EPC lookup, sales-order linked directed picking and a reorder point replenishment dashboard are implemented. Next: hardware reader integrations and supplier lead-time planning.
5. Build procurement matching and supplier collaboration, then extend manufacturing planning and quality controls.
6. Complete HR/payroll and employee lifecycle analytics, followed by support/asset field service workflows.
7. Add analytics distribution/alerts and strengthen API/webhook and mobile capabilities.

The order is a practical dependency sequence. Country-specific payroll, tax, privacy and trade compliance must be configured for each operating jurisdiction before production use.
