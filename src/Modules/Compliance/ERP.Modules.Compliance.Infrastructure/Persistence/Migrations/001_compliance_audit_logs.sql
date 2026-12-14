CREATE TABLE IF NOT EXISTS compliance.audit_logs (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, module varchar(64) NOT NULL, action varchar(120) NOT NULL,
    actor_id varchar(128) NOT NULL, entity_reference varchar(160) NOT NULL, details varchar(1000) NOT NULL, occurred_at timestamptz NOT NULL
);
CREATE INDEX IF NOT EXISTS ix_compliance_audit_logs_occurred ON compliance.audit_logs (tenant_id, occurred_at);
ALTER TABLE compliance.audit_logs ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_audit_logs ON compliance.audit_logs;
CREATE POLICY tenant_isolation_audit_logs ON compliance.audit_logs USING (tenant_id = current_setting('app.current_tenant', true)::uuid);
