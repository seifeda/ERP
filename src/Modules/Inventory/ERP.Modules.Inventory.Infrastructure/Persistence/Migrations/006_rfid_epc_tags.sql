-- Associates an RFID EPC with one serialized inventory unit.
BEGIN;
ALTER TABLE inventory.stock_serials ADD COLUMN IF NOT EXISTS rfid_epc varchar(128) NULL;
CREATE UNIQUE INDEX IF NOT EXISTS uq_stock_serials_tenant_rfid_epc
    ON inventory.stock_serials (tenant_id, rfid_epc) WHERE rfid_epc IS NOT NULL;
COMMIT;
