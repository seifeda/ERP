CREATE TABLE IF NOT EXISTS procurement.supplier_invoices (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    purchase_order_id uuid NOT NULL,
    vendor_id uuid NOT NULL,
    invoice_number varchar(80) NOT NULL,
    invoice_date date NOT NULL,
    currency varchar(3) NOT NULL,
    match_status varchar(24) NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NOT NULL DEFAULT '',
    updated_at timestamptz NULL,
    updated_by varchar(128) NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_procurement_supplier_invoices_tenant_vendor_number
    ON procurement.supplier_invoices (tenant_id, vendor_id, invoice_number);

CREATE TABLE IF NOT EXISTS procurement.supplier_invoice_lines (
    id uuid PRIMARY KEY,
    supplier_invoice_id uuid NOT NULL REFERENCES procurement.supplier_invoices(id) ON DELETE CASCADE,
    purchase_order_line_id uuid NOT NULL,
    item_label varchar(200) NOT NULL,
    quantity numeric(19, 4) NOT NULL,
    unit_price numeric(19, 4) NOT NULL,
    received_quantity_available numeric(19, 4) NOT NULL,
    expected_unit_price numeric(19, 4) NOT NULL
);

ALTER TABLE procurement.supplier_invoices ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_supplier_invoices ON procurement.supplier_invoices;
CREATE POLICY tenant_isolation_supplier_invoices ON procurement.supplier_invoices
    USING (tenant_id = current_setting('app.current_tenant', true)::uuid);
