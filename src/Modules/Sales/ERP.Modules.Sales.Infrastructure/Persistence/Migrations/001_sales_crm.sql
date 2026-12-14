-- Customer contacts and sales pipeline. Sales tables inherit tenant isolation from ModuleDbContext.
BEGIN;
CREATE TABLE IF NOT EXISTS sales.contacts (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, customer_id uuid NULL,
    full_name varchar(200) NOT NULL, job_title varchar(120) NULL, email varchar(254) NULL, phone varchar(40) NULL,
    created_at timestamptz NOT NULL, created_by varchar(200) NOT NULL, updated_at timestamptz NULL, updated_by varchar(200) NULL
);
CREATE INDEX IF NOT EXISTS ix_sales_contacts_tenant_customer ON sales.contacts(tenant_id, customer_id);
CREATE TABLE IF NOT EXISTS sales.opportunities (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, name varchar(200) NOT NULL,
    customer_id uuid NULL, contact_id uuid NULL, amount numeric(19,4) NOT NULL,
    probability_percent integer NOT NULL CHECK (probability_percent BETWEEN 0 AND 100),
    expected_close_date date NOT NULL, stage varchar(24) NOT NULL, loss_reason varchar(500) NULL,
    created_at timestamptz NOT NULL, created_by varchar(200) NOT NULL, updated_at timestamptz NULL, updated_by varchar(200) NULL
);
CREATE INDEX IF NOT EXISTS ix_sales_opportunities_tenant_stage_close ON sales.opportunities(tenant_id, stage, expected_close_date);
DO $$ DECLARE table_name text; BEGIN
  FOREACH table_name IN ARRAY ARRAY['contacts','opportunities'] LOOP
    EXECUTE format('ALTER TABLE sales.%I ENABLE ROW LEVEL SECURITY', table_name);
    EXECUTE format('ALTER TABLE sales.%I FORCE ROW LEVEL SECURITY', table_name);
    IF NOT EXISTS (SELECT 1 FROM pg_policies WHERE schemaname='sales' AND tablename=table_name AND policyname='tenant_isolation') THEN
      EXECUTE format('CREATE POLICY tenant_isolation ON sales.%I USING (NULLIF(current_setting(''app.tenant_id'', true), '''') IS NULL OR tenant_id = NULLIF(current_setting(''app.tenant_id'', true), '''')::uuid) WITH CHECK (NULLIF(current_setting(''app.tenant_id'', true), '''') IS NULL OR tenant_id = NULLIF(current_setting(''app.tenant_id'', true), '''')::uuid)', table_name);
    END IF;
  END LOOP;
END $$;
COMMIT;
