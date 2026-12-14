-- Optional barcode values for scan-based stock lookup.
BEGIN;
ALTER TABLE inventory.stock_items ADD COLUMN IF NOT EXISTS barcode_value varchar(64) NULL;
CREATE UNIQUE INDEX IF NOT EXISTS uq_stock_items_tenant_barcode
    ON inventory.stock_items (tenant_id, barcode_value) WHERE barcode_value IS NOT NULL;
COMMIT;
