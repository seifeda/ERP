-- HR organization master, additive PostgreSQL migration.
-- Apply once per database deployment after the existing hr schema has been provisioned.
BEGIN;

CREATE TABLE IF NOT EXISTS hr.organizations (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    code varchar(32) NOT NULL,
    name varchar(200) NOT NULL,
    currency_code varchar(3) NOT NULL DEFAULT 'ETB',
    is_active boolean NOT NULL DEFAULT true,
    created_at timestamptz NOT NULL,
    created_by varchar(200) NOT NULL,
    updated_at timestamptz NULL,
    updated_by varchar(200) NULL,
    CONSTRAINT uq_organizations_tenant_code UNIQUE (tenant_id, code),
    CONSTRAINT uq_organizations_tenant_id UNIQUE (tenant_id, id)
);

CREATE TABLE IF NOT EXISTS hr.organization_units (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    organization_id uuid NOT NULL,
    parent_unit_id uuid NULL,
    code varchar(32) NOT NULL,
    name varchar(150) NOT NULL,
    type varchar(24) NOT NULL,
    effective_from date NOT NULL,
    effective_to date NULL,
    is_active boolean NOT NULL DEFAULT true,
    created_at timestamptz NOT NULL,
    created_by varchar(200) NOT NULL,
    updated_at timestamptz NULL,
    updated_by varchar(200) NULL,
    CONSTRAINT uq_org_units_tenant_org_code UNIQUE (tenant_id, organization_id, code),
    CONSTRAINT uq_org_units_tenant_org_id UNIQUE (tenant_id, organization_id, id),
    CONSTRAINT fk_org_units_organization FOREIGN KEY (tenant_id, organization_id) REFERENCES hr.organizations(tenant_id, id) ON DELETE RESTRICT,
    CONSTRAINT fk_org_units_parent FOREIGN KEY (tenant_id, organization_id, parent_unit_id) REFERENCES hr.organization_units(tenant_id, organization_id, id) ON DELETE RESTRICT,
    CONSTRAINT ck_org_units_dates CHECK (effective_to IS NULL OR effective_to >= effective_from),
    CONSTRAINT ck_org_units_not_self_parent CHECK (parent_unit_id IS NULL OR parent_unit_id <> id)
);
CREATE INDEX IF NOT EXISTS ix_org_units_tenant_org_parent ON hr.organization_units (tenant_id, organization_id, parent_unit_id);

CREATE TABLE IF NOT EXISTS hr.organization_structure_changes (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    organization_id uuid NOT NULL,
    unit_id uuid NOT NULL,
    previous_parent_unit_id uuid NULL,
    new_parent_unit_id uuid NULL,
    previous_name varchar(150) NOT NULL,
    new_name varchar(150) NOT NULL,
    effective_date date NOT NULL,
    reason varchar(500) NOT NULL,
    created_at timestamptz NOT NULL,
    created_by varchar(200) NOT NULL,
    updated_at timestamptz NULL,
    updated_by varchar(200) NULL,
    CONSTRAINT fk_org_changes_organization FOREIGN KEY (tenant_id, organization_id) REFERENCES hr.organizations(tenant_id, id) ON DELETE RESTRICT,
    CONSTRAINT fk_org_changes_unit FOREIGN KEY (tenant_id, organization_id, unit_id) REFERENCES hr.organization_units(tenant_id, organization_id, id) ON DELETE RESTRICT
);
CREATE INDEX IF NOT EXISTS ix_org_structure_changes_tenant_org_date ON hr.organization_structure_changes (tenant_id, organization_id, effective_date DESC);

CREATE TABLE IF NOT EXISTS hr.job_grades (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    code varchar(32) NOT NULL,
    name varchar(120) NOT NULL,
    minimum_salary numeric(19,4) NOT NULL,
    maximum_salary numeric(19,4) NOT NULL,
    currency_code varchar(3) NOT NULL,
    is_active boolean NOT NULL DEFAULT true,
    created_at timestamptz NOT NULL,
    created_by varchar(200) NOT NULL,
    updated_at timestamptz NULL,
    updated_by varchar(200) NULL,
    CONSTRAINT uq_job_grades_tenant_code UNIQUE (tenant_id, code),
    CONSTRAINT uq_job_grades_tenant_id UNIQUE (tenant_id, id),
    CONSTRAINT ck_job_grades_salary_range CHECK (minimum_salary >= 0 AND maximum_salary >= minimum_salary)
);

CREATE TABLE IF NOT EXISTS hr.positions (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    organization_id uuid NOT NULL,
    organization_unit_id uuid NOT NULL,
    job_grade_id uuid NULL,
    reports_to_position_id uuid NULL,
    code varchar(32) NOT NULL,
    title varchar(150) NOT NULL,
    requirements varchar(4000) NOT NULL DEFAULT '',
    responsibilities varchar(4000) NOT NULL DEFAULT '',
    approved_headcount integer NOT NULL,
    occupied_headcount integer NOT NULL DEFAULT 0,
    effective_from date NOT NULL,
    effective_to date NULL,
    is_active boolean NOT NULL DEFAULT true,
    created_at timestamptz NOT NULL,
    created_by varchar(200) NOT NULL,
    updated_at timestamptz NULL,
    updated_by varchar(200) NULL,
    CONSTRAINT uq_positions_tenant_org_code UNIQUE (tenant_id, organization_id, code),
    CONSTRAINT uq_positions_tenant_id UNIQUE (tenant_id, id),
    CONSTRAINT fk_positions_organization FOREIGN KEY (tenant_id, organization_id) REFERENCES hr.organizations(tenant_id, id) ON DELETE RESTRICT,
    CONSTRAINT fk_positions_unit FOREIGN KEY (tenant_id, organization_id, organization_unit_id) REFERENCES hr.organization_units(tenant_id, organization_id, id) ON DELETE RESTRICT,
    CONSTRAINT fk_positions_grade FOREIGN KEY (tenant_id, job_grade_id) REFERENCES hr.job_grades(tenant_id, id) ON DELETE RESTRICT,
    CONSTRAINT fk_positions_reports_to FOREIGN KEY (tenant_id, reports_to_position_id) REFERENCES hr.positions(tenant_id, id) ON DELETE RESTRICT,
    CONSTRAINT ck_positions_headcount CHECK (approved_headcount > 0 AND occupied_headcount >= 0 AND occupied_headcount <= approved_headcount),
    CONSTRAINT ck_positions_dates CHECK (effective_to IS NULL OR effective_to >= effective_from)
);
CREATE INDEX IF NOT EXISTS ix_positions_tenant_org_unit ON hr.positions (tenant_id, organization_unit_id);

-- Row-level security is applied after the tables exist. Policies permit a missing tenant setting only
-- for trusted migration/administrative paths, matching the platform's tenant isolation convention.
DO $$ BEGIN
    EXECUTE 'ALTER TABLE hr.organizations ENABLE ROW LEVEL SECURITY'; EXECUTE 'ALTER TABLE hr.organizations FORCE ROW LEVEL SECURITY';
    EXECUTE 'DROP POLICY IF EXISTS tenant_isolation ON hr.organizations';
    EXECUTE 'CREATE POLICY tenant_isolation ON hr.organizations USING (NULLIF(current_setting(''app.tenant_id'', true), '''') IS NULL OR tenant_id = NULLIF(current_setting(''app.tenant_id'', true), '''')::uuid) WITH CHECK (NULLIF(current_setting(''app.tenant_id'', true), '''') IS NULL OR tenant_id = NULLIF(current_setting(''app.tenant_id'', true), '''')::uuid)';
EXCEPTION WHEN duplicate_object THEN NULL; END $$;
DO $$ DECLARE table_name text; BEGIN
    FOREACH table_name IN ARRAY ARRAY['organization_units','organization_structure_changes','job_grades','positions'] LOOP
        EXECUTE format('ALTER TABLE hr.%I ENABLE ROW LEVEL SECURITY', table_name);
        EXECUTE format('ALTER TABLE hr.%I FORCE ROW LEVEL SECURITY', table_name);
        EXECUTE format('DROP POLICY IF EXISTS tenant_isolation ON hr.%I', table_name);
        EXECUTE format('CREATE POLICY tenant_isolation ON hr.%I USING (NULLIF(current_setting(''app.tenant_id'', true), '''') IS NULL OR tenant_id = NULLIF(current_setting(''app.tenant_id'', true), '''')::uuid) WITH CHECK (NULLIF(current_setting(''app.tenant_id'', true), '''') IS NULL OR tenant_id = NULLIF(current_setting(''app.tenant_id'', true), '''')::uuid)', table_name);
    END LOOP;
END $$;

COMMIT;
