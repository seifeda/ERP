CREATE TABLE IF NOT EXISTS inventory.stock_transfers (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    transfer_number varchar(40) NOT NULL,
    stock_item_id uuid NOT NULL,
    from_warehouse_id uuid NOT NULL,
    to_warehouse_id uuid NOT NULL,
    quantity numeric(19, 4) NOT NULL,
    status integer NOT NULL,
    dispatched_at timestamptz NOT NULL,
    received_at timestamptz NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NOT NULL DEFAULT '',
    updated_at timestamptz NULL,
    updated_by varchar(128) NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_inventory_stock_transfers_number ON inventory.stock_transfers (tenant_id, transfer_number);
ALTER TABLE inventory.stock_transfers ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_stock_transfers ON inventory.stock_transfers;
CREATE POLICY tenant_isolation_stock_transfers ON inventory.stock_transfers USING (tenant_id = current_setting('app.current_tenant', true)::uuid);

CREATE TABLE IF NOT EXISTS inventory.item_valuations (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    stock_item_id uuid NOT NULL,
    weighted_avg_unit_cost numeric(19, 4) NOT NULL,
    valued_quantity numeric(19, 4) NOT NULL,
    currency varchar(3) NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NOT NULL DEFAULT '',
    updated_at timestamptz NULL,
    updated_by varchar(128) NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_inventory_item_valuations_item ON inventory.item_valuations (tenant_id, stock_item_id);
ALTER TABLE inventory.item_valuations ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_item_valuations ON inventory.item_valuations;
CREATE POLICY tenant_isolation_item_valuations ON inventory.item_valuations USING (tenant_id = current_setting('app.current_tenant', true)::uuid);
