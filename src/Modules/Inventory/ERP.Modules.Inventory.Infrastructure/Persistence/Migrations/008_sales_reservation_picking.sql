-- Reference stock reservation allocations from dedicated sales-order pick waves.
BEGIN;
CREATE TABLE IF NOT EXISTS inventory.stock_reservations (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    stock_item_id uuid NOT NULL REFERENCES inventory.stock_items(id),
    warehouse_id uuid NOT NULL REFERENCES inventory.warehouses(id),
    stock_balance_id uuid NOT NULL REFERENCES inventory.stock_balances(id),
    reference varchar(120) NOT NULL,
    quantity numeric(19,4) NOT NULL,
    picked_quantity numeric(19,4) NULL,
    status varchar(16) NOT NULL,
    serial_numbers text NULL,
    created_at timestamptz NOT NULL,
    created_by varchar(200) NOT NULL,
    updated_at timestamptz NULL,
    updated_by varchar(200) NULL
);
CREATE INDEX IF NOT EXISTS ix_stock_reservations_tenant_reference_wh_status
    ON inventory.stock_reservations (tenant_id, reference, warehouse_id, status);
ALTER TABLE inventory.pick_waves ADD COLUMN IF NOT EXISTS is_reservation_pick boolean NOT NULL DEFAULT false;
ALTER TABLE inventory.pick_wave_lines ADD COLUMN IF NOT EXISTS stock_reservation_id uuid NULL REFERENCES inventory.stock_reservations(id);
ALTER TABLE inventory.stock_reservations ENABLE ROW LEVEL SECURITY;
ALTER TABLE inventory.stock_reservations FORCE ROW LEVEL SECURITY;
DO $$ BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_policies WHERE schemaname='inventory' AND tablename='stock_reservations' AND policyname='tenant_isolation') THEN
        CREATE POLICY tenant_isolation ON inventory.stock_reservations
        USING (NULLIF(current_setting('app.tenant_id', true), '') IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
        WITH CHECK (NULLIF(current_setting('app.tenant_id', true), '') IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
    END IF;
END $$;
COMMIT;
