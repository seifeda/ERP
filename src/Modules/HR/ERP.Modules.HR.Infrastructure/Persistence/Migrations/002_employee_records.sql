-- Additive Phase 2 employee records migration. Apply after 001_organization_master.sql.
BEGIN;

ALTER TABLE hr.employees ADD COLUMN IF NOT EXISTS organization_id uuid NULL;
ALTER TABLE hr.employees ADD COLUMN IF NOT EXISTS organization_unit_id uuid NULL;
ALTER TABLE hr.employees ADD COLUMN IF NOT EXISTS position_id uuid NULL;
ALTER TABLE hr.employees ADD COLUMN IF NOT EXISTS phone varchar(40) NOT NULL DEFAULT '';
ALTER TABLE hr.employees ADD COLUMN IF NOT EXISTS date_of_birth date NULL;
ALTER TABLE hr.employees ADD COLUMN IF NOT EXISTS gender varchar(40) NOT NULL DEFAULT '';
ALTER TABLE hr.employees ADD COLUMN IF NOT EXISTS address varchar(500) NOT NULL DEFAULT '';
ALTER TABLE hr.employees ADD COLUMN IF NOT EXISTS employment_type varchar(24) NOT NULL DEFAULT 'FullTime';
ALTER TABLE hr.employees ADD COLUMN IF NOT EXISTS termination_date date NULL;
ALTER TABLE hr.employees ADD COLUMN IF NOT EXISTS termination_reason varchar(500) NOT NULL DEFAULT '';
ALTER TABLE hr.employees ADD CONSTRAINT uq_employees_tenant_id UNIQUE (tenant_id, id);
ALTER TABLE hr.positions ADD CONSTRAINT uq_positions_assignment_key UNIQUE (tenant_id, organization_id, organization_unit_id, id);
ALTER TABLE hr.employees ADD CONSTRAINT fk_employees_org FOREIGN KEY (tenant_id, organization_id) REFERENCES hr.organizations(tenant_id, id) ON DELETE RESTRICT;
ALTER TABLE hr.employees ADD CONSTRAINT fk_employees_unit FOREIGN KEY (tenant_id, organization_id, organization_unit_id) REFERENCES hr.organization_units(tenant_id, organization_id, id) ON DELETE RESTRICT;
ALTER TABLE hr.employees ADD CONSTRAINT fk_employees_position FOREIGN KEY (tenant_id, organization_id, organization_unit_id, position_id) REFERENCES hr.positions(tenant_id, organization_id, organization_unit_id, id) ON DELETE RESTRICT;
ALTER TABLE hr.employees ADD CONSTRAINT ck_employee_birth_before_hire CHECK (date_of_birth IS NULL OR date_of_birth < hire_date);

CREATE TABLE hr.employee_employment_history (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, employee_id uuid NOT NULL,
    previous_organization_id uuid NULL, previous_organization_unit_id uuid NULL, previous_position_id uuid NULL,
    organization_id uuid NULL, organization_unit_id uuid NULL, position_id uuid NULL,
    change_type varchar(24) NOT NULL, effective_date date NOT NULL, reason varchar(500) NOT NULL,
    employment_type varchar(24) NOT NULL,
    created_at timestamptz NOT NULL, created_by varchar(200) NOT NULL, updated_at timestamptz NULL, updated_by varchar(200) NULL,
    CONSTRAINT fk_employment_history_employee FOREIGN KEY (tenant_id, employee_id) REFERENCES hr.employees(tenant_id, id) ON DELETE RESTRICT
);
CREATE INDEX ix_employment_history_employee_date ON hr.employee_employment_history (tenant_id, employee_id, effective_date DESC);

CREATE TABLE hr.employee_compensation_history (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, employee_id uuid NOT NULL, monthly_salary numeric(19,4) NOT NULL,
    currency_code varchar(3) NOT NULL, effective_date date NOT NULL, reason varchar(500) NOT NULL,
    created_at timestamptz NOT NULL, created_by varchar(200) NOT NULL, updated_at timestamptz NULL, updated_by varchar(200) NULL,
    CONSTRAINT ck_employee_compensation_nonnegative CHECK (monthly_salary >= 0),
    CONSTRAINT fk_compensation_employee FOREIGN KEY (tenant_id, employee_id) REFERENCES hr.employees(tenant_id, id) ON DELETE RESTRICT
);
CREATE INDEX ix_compensation_employee_date ON hr.employee_compensation_history (tenant_id, employee_id, effective_date DESC);

CREATE TABLE hr.employee_qualifications (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, employee_id uuid NOT NULL, qualification_type varchar(50) NOT NULL,
    institution varchar(200) NOT NULL, award varchar(200) NOT NULL, date_awarded date NULL, expires_on date NULL, reference varchar(100) NOT NULL DEFAULT '',
    created_at timestamptz NOT NULL, created_by varchar(200) NOT NULL, updated_at timestamptz NULL, updated_by varchar(200) NULL,
    CONSTRAINT ck_qualification_dates CHECK (expires_on IS NULL OR date_awarded IS NULL OR expires_on >= date_awarded),
    CONSTRAINT fk_qualification_employee FOREIGN KEY (tenant_id, employee_id) REFERENCES hr.employees(tenant_id, id) ON DELETE RESTRICT
);
CREATE INDEX ix_qualifications_employee ON hr.employee_qualifications (tenant_id, employee_id);

CREATE TABLE hr.employee_work_experiences (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, employee_id uuid NOT NULL, employer varchar(200) NOT NULL, job_title varchar(150) NOT NULL,
    start_date date NOT NULL, end_date date NULL, description varchar(2000) NOT NULL DEFAULT '',
    created_at timestamptz NOT NULL, created_by varchar(200) NOT NULL, updated_at timestamptz NULL, updated_by varchar(200) NULL,
    CONSTRAINT ck_work_experience_dates CHECK (end_date IS NULL OR end_date >= start_date),
    CONSTRAINT fk_work_experience_employee FOREIGN KEY (tenant_id, employee_id) REFERENCES hr.employees(tenant_id, id) ON DELETE RESTRICT
);
CREATE INDEX ix_work_experience_employee ON hr.employee_work_experiences (tenant_id, employee_id);

CREATE TABLE hr.employee_emergency_contacts (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, employee_id uuid NOT NULL, name varchar(150) NOT NULL, relationship varchar(80) NOT NULL,
    phone varchar(40) NOT NULL, email varchar(200) NOT NULL DEFAULT '',
    created_at timestamptz NOT NULL, created_by varchar(200) NOT NULL, updated_at timestamptz NULL, updated_by varchar(200) NULL,
    CONSTRAINT fk_emergency_contact_employee FOREIGN KEY (tenant_id, employee_id) REFERENCES hr.employees(tenant_id, id) ON DELETE RESTRICT
);
CREATE INDEX ix_emergency_contacts_employee ON hr.employee_emergency_contacts (tenant_id, employee_id);

CREATE TABLE hr.employee_documents (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, employee_id uuid NOT NULL, document_type varchar(50) NOT NULL,
    file_name varchar(260) NOT NULL, storage_key varchar(500) NOT NULL, expires_on date NULL,
    created_at timestamptz NOT NULL, created_by varchar(200) NOT NULL, updated_at timestamptz NULL, updated_by varchar(200) NULL,
    CONSTRAINT fk_employee_document_employee FOREIGN KEY (tenant_id, employee_id) REFERENCES hr.employees(tenant_id, id) ON DELETE RESTRICT
);
CREATE INDEX ix_employee_documents_employee ON hr.employee_documents (tenant_id, employee_id);

CREATE TABLE hr.employee_contracts (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, employee_id uuid NOT NULL, contract_number varchar(80) NOT NULL,
    contract_type varchar(50) NOT NULL, start_date date NOT NULL, end_date date NULL, document_storage_key varchar(500) NOT NULL DEFAULT '',
    created_at timestamptz NOT NULL, created_by varchar(200) NOT NULL, updated_at timestamptz NULL, updated_by varchar(200) NULL,
    CONSTRAINT uq_employee_contract_number UNIQUE (tenant_id, contract_number),
    CONSTRAINT ck_employee_contract_dates CHECK (end_date IS NULL OR end_date >= start_date),
    CONSTRAINT fk_employee_contract_employee FOREIGN KEY (tenant_id, employee_id) REFERENCES hr.employees(tenant_id, id) ON DELETE RESTRICT
);
CREATE INDEX ix_employee_contracts_employee ON hr.employee_contracts (tenant_id, employee_id);

CREATE TABLE hr.employee_disciplinary_actions (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, employee_id uuid NOT NULL, action_type varchar(80) NOT NULL,
    description varchar(2000) NOT NULL, decision_date date NOT NULL, review_date date NULL, outcome varchar(1000) NOT NULL DEFAULT '',
    created_at timestamptz NOT NULL, created_by varchar(200) NOT NULL, updated_at timestamptz NULL, updated_by varchar(200) NULL,
    CONSTRAINT ck_disciplinary_review_date CHECK (review_date IS NULL OR review_date >= decision_date),
    CONSTRAINT fk_disciplinary_employee FOREIGN KEY (tenant_id, employee_id) REFERENCES hr.employees(tenant_id, id) ON DELETE RESTRICT
);
CREATE INDEX ix_disciplinary_employee_date ON hr.employee_disciplinary_actions (tenant_id, employee_id, decision_date DESC);

-- Legacy employee rows predate assignment/compensation history. Seed a one-time baseline without changing their IDs.
INSERT INTO hr.employee_employment_history (id, tenant_id, employee_id, change_type, effective_date, reason, employment_type, created_at, created_by)
SELECT gen_random_uuid(), e.tenant_id, e.id, 'Onboarded', e.hire_date, 'Migrated baseline', 'FullTime', now(), 'migration'
FROM hr.employees e WHERE NOT EXISTS (SELECT 1 FROM hr.employee_employment_history h WHERE h.tenant_id=e.tenant_id AND h.employee_id=e.id);
INSERT INTO hr.employee_compensation_history (id, tenant_id, employee_id, monthly_salary, currency_code, effective_date, reason, created_at, created_by)
SELECT gen_random_uuid(), e.tenant_id, e.id, e.base_monthly_salary, COALESCE(o.currency_code, 'ETB'), e.hire_date, 'Migrated baseline', now(), 'migration'
FROM hr.employees e LEFT JOIN hr.organizations o ON o.tenant_id=e.tenant_id AND o.id=e.organization_id
WHERE NOT EXISTS (SELECT 1 FROM hr.employee_compensation_history h WHERE h.tenant_id=e.tenant_id AND h.employee_id=e.id);

DO $$ DECLARE table_name text; BEGIN
    FOREACH table_name IN ARRAY ARRAY['employees','employee_employment_history','employee_compensation_history','employee_qualifications',
      'employee_work_experiences','employee_emergency_contacts','employee_documents','employee_contracts','employee_disciplinary_actions'] LOOP
        EXECUTE format('ALTER TABLE hr.%I ENABLE ROW LEVEL SECURITY', table_name);
        EXECUTE format('ALTER TABLE hr.%I FORCE ROW LEVEL SECURITY', table_name);
        EXECUTE format('DROP POLICY IF EXISTS tenant_isolation ON hr.%I', table_name);
        EXECUTE format('CREATE POLICY tenant_isolation ON hr.%I USING (NULLIF(current_setting(''app.tenant_id'', true), '''') IS NULL OR tenant_id = NULLIF(current_setting(''app.tenant_id'', true), '''')::uuid) WITH CHECK (NULLIF(current_setting(''app.tenant_id'', true), '''') IS NULL OR tenant_id = NULLIF(current_setting(''app.tenant_id'', true), '''')::uuid)', table_name);
    END LOOP;
END $$;

COMMIT;
