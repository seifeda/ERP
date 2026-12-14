-- Period close checklist and tenant-safe defaults for existing fiscal periods.
BEGIN;
CREATE TABLE IF NOT EXISTS finance.period_close_checklist_items (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    fiscal_period_id uuid NOT NULL,
    sort_order integer NOT NULL,
    title varchar(250) NOT NULL,
    is_complete boolean NOT NULL DEFAULT false,
    completed_at timestamptz NULL,
    completed_by varchar(200) NULL,
    created_at timestamptz NOT NULL,
    created_by varchar(200) NOT NULL,
    updated_at timestamptz NULL,
    updated_by varchar(200) NULL,
    CONSTRAINT fk_period_close_checklist_fiscal_period
        FOREIGN KEY (fiscal_period_id) REFERENCES finance.fiscal_periods(id) ON DELETE CASCADE,
    CONSTRAINT uq_period_close_checklist_sort UNIQUE (tenant_id, fiscal_period_id, sort_order)
);
INSERT INTO finance.period_close_checklist_items
    (id, tenant_id, fiscal_period_id, sort_order, title, is_complete, created_at, created_by)
SELECT gen_random_uuid(), p.tenant_id, p.id, d.sort_order, d.title, false, now(), 'system'
FROM finance.fiscal_periods p
CROSS JOIN (VALUES
    (1, 'Review and post all journal entries'),
    (2, 'Reconcile bank statement transactions'),
    (3, 'Review accounts receivable and payable balances'),
    (4, 'Review the trial balance and investigate out-of-balance entries'),
    (5, 'Review period adjustments and supporting documentation')
) AS d(sort_order, title)
ON CONFLICT (tenant_id, fiscal_period_id, sort_order) DO NOTHING;
CREATE INDEX IF NOT EXISTS ix_period_close_checklist_tenant_period
    ON finance.period_close_checklist_items (tenant_id, fiscal_period_id, sort_order);
ALTER TABLE finance.period_close_checklist_items ENABLE ROW LEVEL SECURITY;
ALTER TABLE finance.period_close_checklist_items FORCE ROW LEVEL SECURITY;
DO $$ BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_policies WHERE schemaname='finance' AND tablename='period_close_checklist_items' AND policyname='tenant_isolation') THEN
        CREATE POLICY tenant_isolation ON finance.period_close_checklist_items
        USING (NULLIF(current_setting('app.tenant_id', true), '') IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
        WITH CHECK (NULLIF(current_setting('app.tenant_id', true), '') IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
    END IF;
END $$;
COMMIT;
