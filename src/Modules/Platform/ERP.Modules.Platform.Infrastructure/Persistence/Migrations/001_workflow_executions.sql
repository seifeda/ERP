-- Workflow task records created from matching ERP outbox events.
BEGIN;
CREATE TABLE IF NOT EXISTS platform.workflow_executions (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    workflow_id uuid NOT NULL,
    source_event_id uuid NOT NULL,
    source_event varchar(250) NOT NULL,
    task_title varchar(300) NOT NULL,
    status varchar(24) NOT NULL,
    completed_at timestamptz NULL,
    created_at timestamptz NOT NULL,
    created_by varchar(200) NOT NULL,
    updated_at timestamptz NULL,
    updated_by varchar(200) NULL,
    CONSTRAINT uq_workflow_execution_source UNIQUE (tenant_id, workflow_id, source_event_id)
);
CREATE INDEX IF NOT EXISTS ix_workflow_executions_tenant_status_created
    ON platform.workflow_executions (tenant_id, status, created_at DESC);
ALTER TABLE platform.workflow_executions ENABLE ROW LEVEL SECURITY;
ALTER TABLE platform.workflow_executions FORCE ROW LEVEL SECURITY;
DO $$ BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_policies WHERE schemaname='platform' AND tablename='workflow_executions' AND policyname='tenant_isolation') THEN
        CREATE POLICY tenant_isolation ON platform.workflow_executions
        USING (NULLIF(current_setting('app.tenant_id', true), '') IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
        WITH CHECK (NULLIF(current_setting('app.tenant_id', true), '') IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
    END IF;
END $$;
COMMIT;
