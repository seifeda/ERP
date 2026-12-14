-- Directed pick waves with bin/lot suggestions and recorded physical scans.
BEGIN;
CREATE TABLE IF NOT EXISTS inventory.pick_waves (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    number varchar(40) NOT NULL,
    reference varchar(120) NOT NULL,
    warehouse_id uuid NOT NULL REFERENCES inventory.warehouses(id),
    status varchar(16) NOT NULL,
    created_at timestamptz NOT NULL,
    posted_at timestamptz NULL,
    created_by varchar(200) NOT NULL,
    updated_at timestamptz NULL,
    updated_by varchar(200) NULL,
    CONSTRAINT uq_pick_wave_tenant_number UNIQUE (tenant_id, number)
);
CREATE INDEX IF NOT EXISTS ix_pick_waves_tenant_wh_status
    ON inventory.pick_waves (tenant_id, warehouse_id, status);

CREATE TABLE IF NOT EXISTS inventory.pick_wave_lines (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    pick_wave_id uuid NOT NULL REFERENCES inventory.pick_waves(id) ON DELETE CASCADE,
    stock_balance_id uuid NOT NULL REFERENCES inventory.stock_balances(id),
    stock_item_id uuid NOT NULL,
    bin_code varchar(32) NOT NULL,
    lot_number varchar(64) NULL,
    expiration_date date NULL,
    suggested_quantity numeric(19,4) NOT NULL,
    picked_quantity numeric(19,4) NULL,
    suggested_serial_numbers text NULL,
    picked_serial_numbers text NULL,
    created_at timestamptz NOT NULL,
    created_by varchar(200) NOT NULL,
    updated_at timestamptz NULL,
    updated_by varchar(200) NULL
);
CREATE INDEX IF NOT EXISTS ix_pick_wave_lines_tenant_wave
    ON inventory.pick_wave_lines (tenant_id, pick_wave_id);
ALTER TABLE inventory.pick_waves ENABLE ROW LEVEL SECURITY;
ALTER TABLE inventory.pick_waves FORCE ROW LEVEL SECURITY;
ALTER TABLE inventory.pick_wave_lines ENABLE ROW LEVEL SECURITY;
ALTER TABLE inventory.pick_wave_lines FORCE ROW LEVEL SECURITY;
DO $$ BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_policies WHERE schemaname='inventory' AND tablename='pick_waves' AND policyname='tenant_isolation') THEN
        CREATE POLICY tenant_isolation ON inventory.pick_waves
        USING (NULLIF(current_setting('app.tenant_id', true), '') IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
        WITH CHECK (NULLIF(current_setting('app.tenant_id', true), '') IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_policies WHERE schemaname='inventory' AND tablename='pick_wave_lines' AND policyname='tenant_isolation') THEN
        CREATE POLICY tenant_isolation ON inventory.pick_wave_lines
        USING (NULLIF(current_setting('app.tenant_id', true), '') IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
        WITH CHECK (NULLIF(current_setting('app.tenant_id', true), '') IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
    END IF;
END $$;
COMMIT;
