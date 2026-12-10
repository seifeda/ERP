-- Per-unit serial registry for stock items configured for serial tracking.
BEGIN;
ALTER TABLE inventory.stock_items ADD COLUMN IF NOT EXISTS is_serial_tracked boolean NOT NULL DEFAULT false;

CREATE TABLE IF NOT EXISTS inventory.stock_serials (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    stock_item_id uuid NOT NULL REFERENCES inventory.stock_items(id),
    warehouse_id uuid NOT NULL REFERENCES inventory.warehouses(id),
    bin_code varchar(32) NOT NULL,
    lot_number varchar(64) NULL,
    serial_number varchar(100) NOT NULL,
    status varchar(16) NOT NULL,
    reservation_reference varchar(120) NULL,
    received_reference varchar(120) NOT NULL,
    received_at timestamptz NOT NULL,
    issued_at timestamptz NULL,
    issued_reference varchar(120) NULL,
    created_at timestamptz NOT NULL,
    created_by varchar(200) NOT NULL,
    updated_at timestamptz NULL,
    updated_by varchar(200) NULL,
    CONSTRAINT uq_stock_serial_tenant_item_number UNIQUE (tenant_id, stock_item_id, serial_number)
);
CREATE INDEX IF NOT EXISTS ix_stock_serials_tenant_warehouse_status_item
    ON inventory.stock_serials (tenant_id, warehouse_id, status, stock_item_id);
ALTER TABLE inventory.stock_serials ENABLE ROW LEVEL SECURITY;
ALTER TABLE inventory.stock_serials FORCE ROW LEVEL SECURITY;
DO $$ BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_policies WHERE schemaname='inventory' AND tablename='stock_serials' AND policyname='tenant_isolation') THEN
        CREATE POLICY tenant_isolation ON inventory.stock_serials
        USING (NULLIF(current_setting('app.tenant_id', true), '') IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
        WITH CHECK (NULLIF(current_setting('app.tenant_id', true), '') IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
    END IF;
END $$;
COMMIT;
