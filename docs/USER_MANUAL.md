# Ledger ERP — Complete User Manual & Operational Guide

**Version:** `v2.0.0` (Stages 1–5 + Unified Employee Self-Care)  
**Web App (Local Dev):** `http://localhost:5050`  
**API Reference (Scalar):** `http://localhost:5050/scalar/v1`

---

## 1. Implementation & Setup Order (Which Module Must Be Completed First)

ERP modules depend on master data from foundational modules. Always configure your organization in the following exact order so downstream workflows (approvals, stock reservations, 3-way match, auto-AP/AR, self-service) work seamlessly:

```mermaid
flowchart TD
    S0["1. Identity & Governance<br/>Tenants, Modules, Roles, Users"] --> S1["2. Finance Foundations<br/>Chart of Accounts, Fiscal Period, Tax, FX"]
    S0 --> S2["3. HR & Organization Master<br/>Org Units, Grades, Positions, Employees, Shifts"]
    S1 --> S3["4. Inventory Master<br/>Warehouses & Stock Items (SKUs)"]
    S3 --> S4["5. Commercial & Logistics Master<br/>Vendors, Customers, Carriers, QC Plans"]
    S2 --> S5A["6A. Employee Self-Care<br/>Attendance, Leave, Profile, Benefits"]
    S4 --> S5B["6B. Procure-to-Pay (P2P)<br/>Requisition → PO → GR → 3-Way Match → AP"]
    S4 --> S5C["6C. Order-to-Cash (O2C)<br/>CRM → Quote → SO → Pick Wave → Ship → AR"]
    S3 --> S5D["6D. Manufacturing & Quality<br/>BOM → MRP → Production → Backflush → QC"]
    S1 --> S5E["6E. Projects, Support, Assets, Compliance & BI"]
```

### Mandatory Setup Checklist (Order of Execution)

| Order | Module | Required First-Time Setup | UI Route | Why It Must Come First |
| :---: | :--- | :--- | :--- | :--- |
| **1** | **Identity** | Provision Tenant, choose enabled modules, toggle Maker-Checker, create Roles & Users | `/identity/tenants`, `/identity/roles`, `/identity/users` | Controls which modules are active and enforces RBAC & Maker-Checker across all other modules. |
| **2** | **Finance** | Seed standard Chart of Accounts (`1010`–`5200`), open active Fiscal Period, configure Tax Codes & FX Rates | `/finance/accounts`, `/finance/periods`, `/finance/controls` | Required before posting journals, closing periods, or auto-generating AP/AR invoices from Procurement, Sales, and Projects. |
| **3** | **HR** | Create Organization → Units → Job Grades → Positions → Onboard Employees → Link Employee to Identity User → Configure Attendance Policy & Shifts → Leave Balances | `/hr/organization`, `/hr/employees`, `/hr/attendance` | Required before employees can use **Employee Self-Care** (`/self-service`) or run payroll. |
| **4** | **Inventory** | Create Warehouses and Stock Items (SKUs, UOM, barcodes, serial tracking, reorder points) | `/inventory/warehouses`, `/inventory/stock` | Required before creating Purchase Orders, Sales Orders, BOMs, or Quality Inspections. |
| **5** | **Procurement, Sales, Supply Chain, Quality** | Create Vendors, Customers (with credit limits), Carriers, and Inspection Plans | `/procurement/vendors`, `/sales/customers`, `/supplychain/carriers`, `/quality/controls` | Master partners required for P2P, O2C, shipping, and QC workflows. |
| **6** | **Operations & Analytics** | Run daily transactions across P2P, O2C, MRP/Production, Projects, Support, Assets, Self-Care, Compliance & BI | All operational routes | All cross-module automations (auto-AP, auto-AR, FEFO picking, backflushing, quarantine) now operate end-to-end. |

---

## 2. User Roles, Permissions & Module Access Matrix

Ledger ERP uses **Role-Based Access Control (RBAC)** combined with **Per-Tenant Module Entitlements** (disabled modules return `403` and disappear from the sidebar) and **Maker-Checker Dual Control** (a user cannot approve/post their own record when Maker-Checker is enabled for the tenant).

> **Tip (Development Testing):** Use the **Dev Persona Switcher** in the top-right bar to switch between roles (`Dev Admin`, `Finance Maker`, `Finance Checker`, `Procurement Buyer`, `Procurement Approver`, `HR Officer`, `HR Manager`, `Employee (Self-Care)`) in one click.

| Role | Modules & Interfaces Accessible | Exact Permissions | Maker-Checker Role |
| :--- | :--- | :--- | :--- |
| **System / Tenant Admin** | All enabled modules; `/identity/tenants`, `/identity/roles`, `/identity/users` | `*` (or `identity.*`) | Configures tenant modules & toggles Maker-Checker |
| **Finance Maker (Accountant)** | Finance: `/finance/accounts`, `/finance/journals`, `/finance/invoices`, `/finance/controls` | `finance.accounts.read`, `finance.journals.read`, `finance.journals.write`, `finance.invoices.read`, `finance.invoices.write` | **Maker** — creates draft journals & invoices (blocked from posting own journals) |
| **Finance Checker (Controller)** | Finance: `/finance/accounts`, `/finance/journals`, `/finance/periods`, `/finance/trial-balance`, `/finance/statements`, `/finance/reconciliation`, `/finance/controls` | `finance.accounts.read`, `finance.journals.read`, `finance.journals.post`, `finance.periods.read`, `finance.periods.manage`, `finance.payments.write`, `finance.reports.read` | **Checker** — posts draft journals & closes fiscal periods created by Makers |
| **Procurement Buyer** | Procurement: `/procurement/requisitions`, `/procurement/orders`, `/procurement/vendors`, `/procurement/receipts`, `/procurement/invoices` | `procurement.vendors.read`, `procurement.vendors.write`, `procurement.orders.read`, `procurement.orders.write`, `procurement.receipts.write`, `procurement.invoices.read`, `procurement.invoices.write` | **Maker** — creates requisitions & draft POs, receives goods, records supplier invoices |
| **Procurement Approver** | Procurement: `/procurement/requisitions`, `/procurement/orders`, `/procurement/vendors`, `/procurement/invoices` | `procurement.vendors.read`, `procurement.orders.read`, `procurement.orders.approve`, `procurement.invoices.read` | **Checker** — approves requisitions & POs created by Buyers |
| **Warehouse Operator** | Inventory: `/inventory/stock`, `/inventory/warehouses`, `/inventory/movements`, `/inventory/lots`, `/inventory/cycle-counts`, `/inventory/replenishment`, `/inventory/serials`, `/inventory/rfid`, `/inventory/picking`, `/inventory/transfers` | `inventory.stock.read`, `inventory.stock.write`, `inventory.warehouses.read`, `inventory.warehouses.write` | Executes directed pick waves, cycle counts, transfers & stock adjustments |
| **Sales Representative** | Sales: `/sales/crm`, `/sales/customers`, `/sales/quotes`, `/sales/orders` | `sales.customers.read`, `sales.customers.write`, `sales.crm.read`, `sales.crm.write`, `sales.orders.read`, `sales.orders.write`, `sales.orders.confirm` | Creates CRM deals, quotes, sales orders, confirms/ships orders & processes RMAs |
| **Production Planner** | Manufacturing: `/manufacturing/boms`, `/manufacturing/work-centers`, `/manufacturing/orders`, `/manufacturing/mrp` | `manufacturing.boms.read`, `manufacturing.boms.write`, `manufacturing.orders.read`, `manufacturing.orders.write` | Runs MRP, releases/completes production orders, logs shop-floor hours |
| **Quality Inspector** | Quality: `/quality/inspections`, `/quality/ncrs`, `/quality/controls` | `quality.inspections.read`, `quality.inspections.write`, `quality.ncr.write` | Records inspections (auto-quarantines failed stock), closes CAPA, logs calibration |
| **Supply Chain Coordinator** | Supply Chain: `/supplychain/carriers`, `/supplychain/shipments`, `/supplychain/scorecards` | `supplychain.shipments.read`, `supplychain.shipments.write` | Tracks shipments, allocates landed cost, maintains supplier scorecards |
| **HR Officer** | HR: `/hr/organization`, `/hr/employees`, `/hr/leaves`, `/hr/attendance`, `/hr/recruitment`, `/hr/talent` | `hr.organization.read`, `hr.organization.write`, `hr.employees.read`, `hr.employees.write`, `hr.employees.sensitive.read`, `hr.employees.sensitive.write`, `hr.attendance.read`, `hr.attendance.policy.write`, `hr.recruitment.read`, `hr.recruitment.write` | **Maker** — onboards employees, links identity accounts, manages org/shifts/recruitment |
| **HR Manager** | HR: `/hr/employees`, `/hr/leaves`, `/hr/talent`, `/hr/payroll` | `hr.employees.read`, `hr.employees.write`, `hr.leaves.approve`, `hr.overtime.approve`, `hr.payroll.run`, `hr.recruitment.approve`, `hr.recruitment.offer` | **Checker** — approves leave requests & employee profile update requests, runs payroll |
| **Employee (Self-Care)** | Self-Care: `/self-service` (direct shortcut under **Workspace**) | `hr.self_service.access`, `hr.attendance.self` | Sees **only** their own shift attendance, leave balances/requests, profile summary, update requests & benefits |
| **Project Manager** | Projects: `/projects`, `/projects/tracking` | `projects.read`, `projects.write` | Manages projects, milestones, WBS tasks, billable time & triggers Finance AR billing |
| **Support & Asset Officer** | Support & Assets: `/support/tickets`, `/support/service`, `/assets`, `/assets/maintenance` | `support.tickets.read`, `support.tickets.write`, `assets.read`, `assets.write`, `assets.depreciation.run` | Handles tickets/KB/warranties/field service and fixed asset depreciation/maintenance/disposal |
| **Compliance / Auditor & Executive** | Compliance & Analytics: `/compliance/risks`, `/compliance/audit`, `/analytics/dashboard`, `/analytics/alerts` | `compliance.risks.read`, `compliance.risks.write`, `compliance.sod.evaluate`, `analytics.dashboards.read`, `analytics.reports.execute` | Evaluates SoD conflicts, audits immutable logs, monitors KPI alerts & exports CSV |

---

## 3. Step-by-Step Worked Examples (End-to-End Walkthroughs)

### Walkthrough 0: Initial Company Setup (Admin)
1. **Configure Organization Modules & Controls (`/identity/tenants`)**
   - Click **Provision tenant** (or **Configure** on an existing tenant).
   - Check **Enforce Maker-Checker dual control**.
   - Select either **Enable all ERP modules (*)** or pick only the modules this organization needs (e.g., `Finance`, `Procurement`, `Inventory`, `HR & Payroll`). `Identity` is always enabled.
   - Click **Save configuration**. Disabled modules immediately disappear from the sidebar and their APIs return `403`.
2. **Create Roles & Assign Users (`/identity/roles` → `/identity/users`)**
   - In `/identity/roles`, click **Add role**, name it `Finance Checker`, check `finance.journals.post` and `finance.periods.manage` from the permission catalog, and save.
   - In `/identity/users`, click **Add user**, enter email & name, and click **Assign role** to attach roles.
3. **Initialize Finance (`/finance/accounts` → `/finance/controls`)**
   - In `/finance/accounts`, click **Seed standard chart** to create standard accounts (`1010 Cash`, `4010 Sales Revenue`, `5200 Operating Expense`, etc.) and open the current fiscal period.
   - In `/finance/controls`, add tax code `VAT15` (`15%`, `Sales & Purchase`), set an annual budget of `50,000` on account `5200`, and record FX rate `USD → ETB = 125.50`.
4. **Initialize Inventory (`/inventory/warehouses` → `/inventory/stock`)**
   - In `/inventory/warehouses`, create warehouse `WH-MAIN` (`Main Hub`).
   - In `/inventory/stock`, create item `SKU-100` (`Industrial Bearing`, UOM `EA`, Reorder Point `5`).

---

### Walkthrough A: Procure-to-Pay (P2P) with Maker-Checker & Auto-AP
1. **Create Vendor (`/procurement/vendors` as `Procurement Buyer`)**
   - Create vendor `V-001` (`Steel Co`).
2. **Submit Purchase Requisition (`/procurement/requisitions` as `Procurement Buyer`)**
   - Click **New requisition**, Department `Operations`, item `SKU-100`, Qty `10`, Estimated Price `25.00`, click **Submit requisition**.
   - *(Maker-Checker test)* If the Buyer tries to click **Approve** on their own requisition, the system blocks it (`403 security.maker_checker_violation`).
3. **Approve & Convert to PO (`/procurement/requisitions` as `Procurement Approver`)**
   - Switch persona to **Procurement Approver**, click **Approve** on the requisition.
   - Click **Convert to PO**, select vendor `Steel Co`, currency `USD` → creates draft PO `PO-YYYYMM-0001`.
4. **Approve PO (`/procurement/orders` as `Procurement Approver`)**
   - Click **Approve** on `PO-YYYYMM-0001`.
5. **Receive Goods (`/procurement/receipts` as `Procurement Buyer`)**
   - Select `PO-YYYYMM-0001`, warehouse `WH-MAIN`, item `SKU-100`, quantity `10` → Inventory stock increases by `10` automatically.
6. **Optional Incoming Quality Inspection (`/quality/inspections`)**
   - Record an inspection for `SKU-100`. If marked **Failed** with a warehouse & quarantine quantity (e.g., `2`), those `2` units are automatically moved into the `QUARANTINE` bin and an **NCR** is opened.
7. **3-Way Match & Automatic Finance AP (`/procurement/invoices`)**
   - Click **Record supplier invoice**, select `PO-YYYYMM-0001`, enter vendor invoice `VINV-100`, billed qty `10`, unit price `25.00`.
   - Because `Billed Qty <= Received Qty` and `Billed Price == PO Price`, status becomes **Matched** and an **AP Invoice (`250.00 USD`) is automatically posted in Finance** (`/finance/invoices`).
   - *(If quantity exceeds received qty or price differs by > 0.01, status is flagged **Exception** and AP is NOT auto-posted.)*

---

### Walkthrough B: Order-to-Cash (O2C) with Directed Picking, Auto-AR & RMA
1. **Create Customer & CRM Deal (`/sales/customers` → `/sales/crm`)**
   - Create customer `C-001` (`Retail Corp`, Credit Limit `10,000`, Terms `NET30`).
   - Optionally track the lead in `/sales/crm` (Contacts & weighted Opportunity pipeline).
2. **Create Quotation & Convert to Sales Order (`/sales/quotes`)**
   - Create a quotation for `Retail Corp`, warehouse `WH-MAIN`, item `SKU-100`, Qty `4`, Unit Price `50.00`, Discount `10%` (Total `180.00`).
   - Click **Convert to SO** → creates draft Sales Order `SO-YYYYMM-0001`.
3. **Confirm Sales Order (`/sales/orders`)**
   - Click **Confirm** on `SO-YYYYMM-0001`.
   - The system validates customer credit, reserves stock in FEFO order, and **automatically generates a Directed Pick Wave** in Inventory.
4. **Complete Directed Pick Wave (`/inventory/picking`)**
   - *(Shipment gate)* Trying to ship `SO-YYYYMM-0001` before picking is blocked (`409`).
   - Open the pick wave for `SO-YYYYMM-0001`, enter picked quantity `4`, and click **Post pick wave**.
5. **Ship Sales Order → Automatic Finance AR (`/sales/orders`)**
   - Click **Ship** on `SO-YYYYMM-0001`.
   - An **AR Invoice (`180.00 USD`) is automatically created in Finance** (`/finance/invoices`).
6. **Process Return / RMA (if needed) (`/sales/quotes`)**
   - Under **Customer returns (RMA)**, select `SO-YYYYMM-0001`, enter credit amount `45.00`, reason `Damaged unit`, and click **Log RMA request**.
   - Click **Approve & post credit** → automatically posts a credit memo in Finance.

---

### Walkthrough C: Manufacturing (MRP → Production → Backflushing)
1. **Create BOM (`/manufacturing/boms`)**
   - Create `BOM-01` for finished item `Gearbox` requiring `2 × Steel Plate`.
2. **Run MRP Explosion (`/manufacturing/mrp`)**
   - Select `BOM-01`, Demand Quantity `5`, click **Run MRP explosion**.
   - The system compares `10` required `Steel Plate` units against live Inventory on-hand balances (excluding quarantined stock) and shows the exact shortage to procure.
3. **Execute Production & Backflush (`/manufacturing/orders` → `/manufacturing/mrp`)**
   - Create a Production Order for `2` units, click **Release**.
   - In `/manufacturing/mrp`, log operator labor & machine hours under **Shop-floor logs**.
   - Click **Complete** on the Production Order → automatically **backflushes (consumes)** `4 × Steel Plate` from Inventory and **receives** `2 × Gearbox` into Inventory.

---

### Walkthrough D: Employee Self-Care & HR Review (Unified Hub)
1. **HR Preparation (`/hr/organization` → `/hr/employees` → `/hr/attendance` → `/hr/talent`)**
   - Onboard employee `EMP-01` (`Meron`), open their profile and link their **Identity User ID** (e.g., `emp-self`).
   - Configure an Attendance Policy (company timezone) & assign a Shift Pattern in `/hr/attendance`, configure Leave Balances, and enroll a Benefit plan (`Medical Plus`) in `/hr/talent`.
2. **Employee Uses Self-Care (`/self-service` as `Employee (Self-Care)`)**
   - Switch to **Employee (Self-Care)** in the top bar — the sidebar shows only **Overview** and **Employee Self-Care**.
   - **Tab 1 — Attendance & Shift:** View live company time & assigned shift window; click **Clock in for shift** / **Clock out**.
   - **Tab 2 — Leave & Balances:** Check remaining-day meters; click **+ Request leave** to submit Annual/Sick leave and track approval status.
   - **Tab 3 — Profile & Requests:** Review personal & employment summary; if a phone number or address is wrong, click **+ Report issue / request update**, select `Phone`, enter the new number & reason, and click **Submit to HR**.
   - **Tab 4 — My Benefits:** Review enrolled plans and monthly employer vs. employee contribution totals.
3. **HR Approves Requests (`/hr/leaves` & `/hr/talent` as `HR Manager`)**
   - Switch to **HR Manager**.
   - Approve the leave request in `/hr/leaves` (Maker-Checker enforced).
   - Under **Employee profile update requests** in `/hr/talent`, click **Approve** — the employee's phone number is **automatically updated** on their HR record and reflected immediately in `/self-service`.

---

### Walkthrough E: Finance Period Close, Compliance & BI Analytics
1. **Journal Posting (Maker-Checker) (`/finance/journals`)**
   - `Finance Maker` creates a balanced draft journal entry.
   - `Finance Checker` posts the journal entry → Trial Balance (`/finance/trial-balance`), Financial Statements (`/finance/statements`), and Budget vs. Actuals (`/finance/controls`) update immediately.
2. **Bank Reconciliation (`/finance/reconciliation`)**
   - Upload a CSV bank statement (auto-deduplicated) and match ranked payment suggestions.
3. **Fiscal Period Close (`/finance/periods`)**
   - Complete all 5 period-close checklist attestations, then close the period as a second user (Maker-Checker enforced).
4. **Compliance & Analytics (`/compliance/risks`, `/compliance/audit`, `/analytics/alerts`)**
   - Define SoD rules and evaluate role combinations via `/api/v1/compliance/sod/evaluate`; search the immutable audit trail at `/compliance/audit`.
   - Set KPI min/max alert thresholds at `/analytics/alerts` and click **Export KPIs CSV** to download `erp-kpis.csv`.

---

## 4. Complete Module & Interface Directory

| Module | Page / Interface | Route | Required Permission |
| :--- | :--- | :--- | :--- |
| **Workspace** | Overview | `/` | Authenticated |
| **Workspace** | Employee Self-Care (Shortcut) | `/self-service` | `hr.self_service.access` |
| **Finance** | Chart of Accounts | `/finance/accounts` | `finance.accounts.read` |
| **Finance** | Journal Entries | `/finance/journals` | `finance.journals.read` |
| **Finance** | Invoices & Payments (AP/AR) | `/finance/invoices` | `finance.invoices.read` |
| **Finance** | Bank Reconciliation | `/finance/reconciliation` | `finance.payments.write` |
| **Finance** | Trial Balance | `/finance/trial-balance` | `finance.reports.read` |
| **Finance** | Financial Statements (P&L / BS) | `/finance/statements` | `finance.reports.read` |
| **Finance** | Tax, Budgets & FX | `/finance/controls` | `finance.reports.read` |
| **Finance** | Fiscal Periods & Close Checklist | `/finance/periods` | `finance.periods.read` |
| **Inventory** | Stock & Items | `/inventory/stock` | `inventory.stock.read` |
| **Inventory** | Warehouses | `/inventory/warehouses` | `inventory.warehouses.read` |
| **Inventory** | Stock Movements | `/inventory/movements` | `inventory.stock.read` |
| **Inventory** | Lot Traceability (FEFO) | `/inventory/lots` | `inventory.stock.read` |
| **Inventory** | Cycle Counts | `/inventory/cycle-counts` | `inventory.stock.read` |
| **Inventory** | Replenishment | `/inventory/replenishment` | `inventory.stock.read` |
| **Inventory** | Serial Tracking | `/inventory/serials` | `inventory.stock.read` |
| **Inventory** | RFID Lookup | `/inventory/rfid` | `inventory.stock.read` |
| **Inventory** | Directed Picking | `/inventory/picking` | `inventory.stock.read` |
| **Inventory** | Transfers & Valuation | `/inventory/transfers` | `inventory.stock.read` |
| **Procurement** | Purchase Orders | `/procurement/orders` | `procurement.orders.read` |
| **Procurement** | Purchase Requisitions | `/procurement/requisitions` | `procurement.orders.read` |
| **Procurement** | Vendors | `/procurement/vendors` | `procurement.vendors.read` |
| **Procurement** | Goods Receipts | `/procurement/receipts` | `procurement.orders.read` |
| **Procurement** | Supplier Invoices (3-Way Match) | `/procurement/invoices` | `procurement.invoices.read` |
| **Sales** | Sales Orders | `/sales/orders` | `sales.orders.read` |
| **Sales** | Quotes & Returns (RMA) | `/sales/quotes` | `sales.orders.read` |
| **Sales** | Customers | `/sales/customers` | `sales.customers.read` |
| **Sales** | CRM Pipeline | `/sales/crm` | `sales.crm.read` |
| **Manufacturing** | Production Orders | `/manufacturing/orders` | `manufacturing.orders.read` |
| **Manufacturing** | Bills of Materials | `/manufacturing/boms` | `manufacturing.boms.read` |
| **Manufacturing** | Work Centers | `/manufacturing/work-centers` | `manufacturing.boms.read` |
| **Manufacturing** | MRP & Shop Floor | `/manufacturing/mrp` | `manufacturing.orders.read` |
| **Quality** | Inspections | `/quality/inspections` | `quality.inspections.read` |
| **Quality** | NCR & CAPA | `/quality/ncrs` | `quality.inspections.read` |
| **Quality** | Plans & Calibration | `/quality/controls` | `quality.inspections.read` |
| **Supply Chain** | Shipments & Landed Cost | `/supplychain/shipments` | `supplychain.shipments.read` |
| **Supply Chain** | Carriers | `/supplychain/carriers` | `supplychain.shipments.read` |
| **Supply Chain** | Supplier Scorecards | `/supplychain/scorecards` | `supplychain.shipments.read` |
| **HR & Payroll** | Employees | `/hr/employees` | `hr.employees.sensitive.read` |
| **HR & Payroll** | Organization Structure | `/hr/organization` | `hr.organization.read` |
| **HR & Payroll** | Leave Requests | `/hr/leaves` | `hr.employees.read` |
| **HR & Payroll** | Attendance & Shifts | `/hr/attendance` | `hr.attendance.policy.write` |
| **HR & Payroll** | Employee Self-Care | `/self-service` | `hr.self_service.access` |
| **HR & Payroll** | Recruitment & Onboarding | `/hr/recruitment` | `hr.recruitment.read` |
| **HR & Payroll** | Talent, Benefits & Profile Reviews | `/hr/talent` | `hr.employees.read` |
| **HR & Payroll** | Payroll Runs | `/hr/payroll` | `hr.payroll.run` |
| **Projects** | Projects & Milestones | `/projects` | `projects.read` |
| **Projects** | Tasks, Time & Billing | `/projects/tracking` | `projects.read` |
| **Support** | Ticket Inbox | `/support/tickets` | `support.tickets.read` |
| **Support** | KB, Warranties & Field Service | `/support/service` | `support.tickets.read` |
| **Assets** | Fixed Asset Register | `/assets` | `assets.read` |
| **Assets** | Maintenance & Disposal | `/assets/maintenance` | `assets.read` |
| **Compliance** | Risk & SoD Governance | `/compliance/risks` | `compliance.risks.read` |
| **Compliance** | Immutable Audit Trail | `/compliance/audit` | `compliance.risks.read` |
| **Analytics** | Executive KPIs | `/analytics/dashboard` | `analytics.dashboards.read` |
| **Analytics** | KPI Alerts & Exports | `/analytics/alerts` | `analytics.dashboards.read` |
| **Platform** | Workflows & Webhooks | `/platform/automation` | `platform.workflows.read` |
| **Identity** | Users | `/identity/users` | `identity.users.read` |
| **Identity** | Roles & Permissions | `/identity/roles` | `identity.roles.read` |
| **Identity** | Tenants & Modules | `/identity/tenants` | `identity.tenants.read` |
