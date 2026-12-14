CREATE TABLE IF NOT EXISTS supplychain.supplier_scorecards (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    vendor_code varchar(40) NOT NULL,
    vendor_name varchar(150) NOT NULL,
    period_label varchar(32) NOT NULL,
    on_time_delivery_pct numeric(5, 2) NOT NULL,
    quality_pass_rate_pct numeric(5, 2) NOT NULL,
    average_lead_time_days integer NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NOT NULL DEFAULT '',
    updated_at timestamptz NULL,
    updated_by varchar(128) NULL
);
CREATE INDEX IF NOT EXISTS ix_supplychain_scorecards_vendor ON supplychain.supplier_scorecards (tenant_id, vendor_code, period_label);
ALTER TABLE supplychain.supplier_scorecards ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_supplier_scorecards ON supplychain.supplier_scorecards;
CREATE POLICY tenant_isolation_supplier_scorecards ON supplychain.supplier_scorecards USING (tenant_id = current_setting('app.current_tenant', true)::uuid);
