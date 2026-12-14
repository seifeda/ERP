-- Add expiration tracking to inventory lot balances and movement history.
BEGIN;
ALTER TABLE inventory.stock_balances ADD COLUMN IF NOT EXISTS expiration_date date NULL;
ALTER TABLE inventory.stock_movements ADD COLUMN IF NOT EXISTS expiration_date date NULL;
CREATE INDEX IF NOT EXISTS ix_stock_balances_tenant_item_lot_expiration
    ON inventory.stock_balances (tenant_id, stock_item_id, lot_number, expiration_date);
COMMIT;
