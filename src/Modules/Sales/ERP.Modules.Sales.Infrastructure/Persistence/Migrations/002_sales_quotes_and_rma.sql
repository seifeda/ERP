CREATE TABLE IF NOT EXISTS sales.quotations (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    quote_number varchar(40) NOT NULL,
    customer_id uuid NOT NULL,
    warehouse_id uuid NOT NULL,
    valid_until date NOT NULL,
    currency varchar(3) NOT NULL,
    status integer NOT NULL,
    converted_sales_order_id uuid NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NOT NULL DEFAULT '',
    updated_at timestamptz NULL,
    updated_by varchar(128) NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_sales_quotations_number ON sales.quotations (tenant_id, quote_number);
ALTER TABLE sales.quotations ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_quotations ON sales.quotations;
CREATE POLICY tenant_isolation_quotations ON sales.quotations USING (tenant_id = current_setting('app.current_tenant', true)::uuid);

CREATE TABLE IF NOT EXISTS sales.quotation_lines (
    id uuid PRIMARY KEY,
    sales_quotation_id uuid NOT NULL REFERENCES sales.quotations(id) ON DELETE CASCADE,
    stock_item_id uuid NOT NULL,
    item_label varchar(200) NOT NULL,
    quantity numeric(19, 4) NOT NULL,
    unit_price numeric(19, 4) NOT NULL,
    discount_pct numeric(5, 2) NOT NULL
);

CREATE TABLE IF NOT EXISTS sales.return_authorizations (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    rma_number varchar(40) NOT NULL,
    sales_order_id uuid NOT NULL,
    customer_id uuid NOT NULL,
    reason varchar(400) NOT NULL,
    credit_amount numeric(19, 4) NOT NULL,
    currency varchar(3) NOT NULL,
    status integer NOT NULL,
    finance_credit_invoice_id uuid NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NOT NULL DEFAULT '',
    updated_at timestamptz NULL,
    updated_by varchar(128) NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_sales_rma_number ON sales.return_authorizations (tenant_id, rma_number);
ALTER TABLE sales.return_authorizations ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_return_authorizations ON sales.return_authorizations;
CREATE POLICY tenant_isolation_return_authorizations ON sales.return_authorizations USING (tenant_id = current_setting('app.current_tenant', true)::uuid);
