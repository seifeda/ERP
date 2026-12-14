CREATE TABLE IF NOT EXISTS manufacturing.shop_floor_logs (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    production_order_id uuid NOT NULL,
    work_center_id uuid NULL,
    operator_name varchar(150) NOT NULL,
    labor_hours numeric(10, 2) NOT NULL,
    machine_hours numeric(10, 2) NOT NULL,
    notes varchar(400) NULL,
    logged_at timestamptz NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NOT NULL DEFAULT '',
    updated_at timestamptz NULL,
    updated_by varchar(128) NULL
);
CREATE INDEX IF NOT EXISTS ix_manufacturing_shop_floor_order ON manufacturing.shop_floor_logs (tenant_id, production_order_id);
ALTER TABLE manufacturing.shop_floor_logs ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_shop_floor_logs ON manufacturing.shop_floor_logs;
CREATE POLICY tenant_isolation_shop_floor_logs ON manufacturing.shop_floor_logs USING (tenant_id = current_setting('app.current_tenant', true)::uuid);
