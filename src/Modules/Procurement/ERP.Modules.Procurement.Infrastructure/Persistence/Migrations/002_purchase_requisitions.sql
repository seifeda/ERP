CREATE TABLE IF NOT EXISTS procurement.purchase_requisitions (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    requisition_number varchar(40) NOT NULL,
    department varchar(120) NOT NULL,
    needed_by_date date NOT NULL,
    justification varchar(500) NULL,
    status integer NOT NULL,
    converted_purchase_order_id uuid NULL,
    approved_at timestamptz NULL,
    approved_by varchar(128) NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NOT NULL DEFAULT '',
    updated_at timestamptz NULL,
    updated_by varchar(128) NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_procurement_requisitions_number ON procurement.purchase_requisitions (tenant_id, requisition_number);
ALTER TABLE procurement.purchase_requisitions ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_purchase_requisitions ON procurement.purchase_requisitions;
CREATE POLICY tenant_isolation_purchase_requisitions ON procurement.purchase_requisitions USING (tenant_id = current_setting('app.current_tenant', true)::uuid);

CREATE TABLE IF NOT EXISTS procurement.purchase_requisition_lines (
    id uuid PRIMARY KEY,
    purchase_requisition_id uuid NOT NULL REFERENCES procurement.purchase_requisitions(id) ON DELETE CASCADE,
    stock_item_id uuid NOT NULL,
    item_label varchar(200) NOT NULL,
    quantity numeric(19, 4) NOT NULL,
    estimated_unit_price numeric(19, 4) NOT NULL
);
