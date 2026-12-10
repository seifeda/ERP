-- Keep expected serials from the snapshot and the physical serial scan per count line.
BEGIN;
ALTER TABLE inventory.cycle_count_lines ADD COLUMN IF NOT EXISTS expected_serial_numbers text NULL;
ALTER TABLE inventory.cycle_count_lines ADD COLUMN IF NOT EXISTS counted_serial_numbers text NULL;
ALTER TABLE inventory.cycle_count_lines ADD COLUMN IF NOT EXISTS expected_reserved_quantity numeric(19,4) NOT NULL DEFAULT 0;
COMMIT;
