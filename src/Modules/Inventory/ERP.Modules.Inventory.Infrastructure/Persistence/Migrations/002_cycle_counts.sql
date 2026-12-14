-- Warehouse cycle count snapshots and counted lines.
BEGIN;
CREATE TABLE IF NOT EXISTS inventory.cycle_counts (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    number varchar(40) NOT NULL,
    warehouse_id uuid NOT NULL REFERENCES inventory.warehouses(id),
    status varchar(16) NOT NULL,
    started_at timestamptz NOT NULL,
    posted_at timestamptz NULL,
    posted_by varchar(200) NULL,
    created_at timestamptz NOT NULL,
    created_by varchar(200) NOT NULL,
    updated_at timestamptz NULL,
    updated_by varchar(200) NULL,
    CONSTRAINT uq_cycle_count_tenant_number UNIQUE (tenant_id, number)
);
CREATE INDEX IF NOT EXISTS ix_cycle_counts_tenant_warehouse_status
    ON inventory.cycle_counts (tenant_id, warehouse_id, status);

CREATE TABLE IF NOT EXISTS inventory.cycle_count_lines (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    cycle_count_id uuid NOT NULL REFERENCES inventory.cycle_counts(id) ON DELETE CASCADE,
    stock_balance_id uuid NOT NULL REFERENCES inventory.stock_balances(id),
    stock_item_id uuid NOT NULL,
    bin_code varchar(32) NOT NULL,
    lot_number varchar(64) NULL,
    expiration_date date NULL,
    expected_quantity numeric(19,4) NOT NULL,
    counted_quantity numeric(19,4) NULL,
    created_at timestamptz NOT NULL,
    created_by varchar(200) NOT NULL,
    updated_at timestamptz NULL,
    updated_by varchar(200) NULL,
    CONSTRAINT uq_cycle_count_line_balance UNIQUE (tenant_id, cycle_count_id, stock_balance_id)
);
CREATE INDEX IF NOT EXISTS ix_cycle_count_lines_tenant_count
    ON inventory.cycle_count_lines (tenant_id, cycle_count_id);

ALTER TABLE inventory.cycle_counts ENABLE ROW LEVEL SECURITY;
ALTER TABLE inventory.cycle_counts FORCE ROW LEVEL SECURITY;
ALTER TABLE inventory.cycle_count_lines ENABLE ROW LEVEL SECURITY;
ALTER TABLE inventory.cycle_count_lines FORCE ROW LEVEL SECURITY;
DO $$ BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_policies WHERE schemaname='inventory' AND tablename='cycle_counts' AND policyname='tenant_isolation') THEN
        CREATE POLICY tenant_isolation ON inventory.cycle_counts
        USING (NULLIF(current_setting('app.tenant_id', true), '') IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
        WITH CHECK (NULLIF(current_setting('app.tenant_id', true), '') IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_policies WHERE schemaname='inventory' AND tablename='cycle_count_lines' AND policyname='tenant_isolation') THEN
        CREATE POLICY tenant_isolation ON inventory.cycle_count_lines
        USING (NULLIF(current_setting('app.tenant_id', true), '') IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
        WITH CHECK (NULLIF(current_setting('app.tenant_id', true), '') IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
    END IF;
END $$;
COMMIT;
