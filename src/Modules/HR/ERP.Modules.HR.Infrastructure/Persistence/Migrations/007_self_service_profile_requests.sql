CREATE TABLE IF NOT EXISTS hr.profile_update_requests (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    employee_id uuid NOT NULL,
    field_name varchar(64) NOT NULL,
    current_value varchar(300) NOT NULL,
    requested_value varchar(300) NOT NULL,
    reason varchar(500) NOT NULL,
    status integer NOT NULL,
    reviewed_by varchar(128) NULL,
    reviewed_at timestamptz NULL,
    review_notes varchar(500) NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NOT NULL DEFAULT '',
    updated_at timestamptz NULL,
    updated_by varchar(128) NULL
);
CREATE INDEX IF NOT EXISTS ix_hr_profile_update_requests_emp ON hr.profile_update_requests (tenant_id, employee_id, status);
ALTER TABLE hr.profile_update_requests ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_profile_update_requests ON hr.profile_update_requests;
CREATE POLICY tenant_isolation_profile_update_requests ON hr.profile_update_requests USING (tenant_id = current_setting('app.current_tenant', true)::uuid);
