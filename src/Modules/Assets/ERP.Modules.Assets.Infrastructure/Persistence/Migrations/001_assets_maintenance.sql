CREATE TABLE IF NOT EXISTS assets.maintenance_work_orders (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, work_order_number varchar(40) NOT NULL, asset_id uuid NOT NULL,
    description varchar(400) NOT NULL, scheduled_date date NOT NULL, estimated_cost numeric(19,4) NOT NULL, status integer NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(), created_by varchar(128) NOT NULL DEFAULT '', updated_at timestamptz NULL, updated_by varchar(128) NULL
);
ALTER TABLE assets.maintenance_work_orders ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_maintenance_work_orders ON assets.maintenance_work_orders;
CREATE POLICY tenant_isolation_maintenance_work_orders ON assets.maintenance_work_orders USING (tenant_id = current_setting('app.current_tenant', true)::uuid);
