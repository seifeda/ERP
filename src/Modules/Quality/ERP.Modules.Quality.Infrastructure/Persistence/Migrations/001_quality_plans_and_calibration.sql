CREATE TABLE IF NOT EXISTS quality.inspection_plans (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    code varchar(40) NOT NULL,
    name varchar(150) NOT NULL,
    stage integer NOT NULL,
    checklist_criteria varchar(1000) NOT NULL,
    is_active boolean NOT NULL DEFAULT true,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NOT NULL DEFAULT '',
    updated_at timestamptz NULL,
    updated_by varchar(128) NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_quality_inspection_plans_code ON quality.inspection_plans (tenant_id, code);
ALTER TABLE quality.inspection_plans ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_inspection_plans ON quality.inspection_plans;
CREATE POLICY tenant_isolation_inspection_plans ON quality.inspection_plans USING (tenant_id = current_setting('app.current_tenant', true)::uuid);

CREATE TABLE IF NOT EXISTS quality.calibration_records (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    equipment_code varchar(40) NOT NULL,
    equipment_name varchar(150) NOT NULL,
    last_calibrated_date date NOT NULL,
    next_due_date date NOT NULL,
    certificate_number varchar(80) NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NOT NULL DEFAULT '',
    updated_at timestamptz NULL,
    updated_by varchar(128) NULL
);
CREATE INDEX IF NOT EXISTS ix_quality_calibration_equipment ON quality.calibration_records (tenant_id, equipment_code);
ALTER TABLE quality.calibration_records ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_calibration_records ON quality.calibration_records;
CREATE POLICY tenant_isolation_calibration_records ON quality.calibration_records USING (tenant_id = current_setting('app.current_tenant', true)::uuid);
