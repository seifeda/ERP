-- Phase 5 HR recruitment and onboarding foundation. Apply after 003_leave_time_attendance.sql.
BEGIN;
CREATE TABLE IF NOT EXISTS hr.vacancy_requests (
 id uuid PRIMARY KEY, tenant_id uuid NOT NULL, position_id uuid NOT NULL, headcount integer NOT NULL,
 business_reason varchar(2000) NOT NULL, requested_start_date date NOT NULL, status integer NOT NULL,
 created_at timestamptz NOT NULL, created_by varchar(200) NOT NULL, updated_at timestamptz NULL, updated_by varchar(200) NULL,
 CONSTRAINT ck_vacancy_request_headcount CHECK (headcount > 0), CONSTRAINT uq_vacancy_request_tenant_id UNIQUE (tenant_id,id),
 CONSTRAINT fk_vacancy_request_position FOREIGN KEY (tenant_id,position_id) REFERENCES hr.positions(tenant_id,id) ON DELETE RESTRICT
);
CREATE INDEX IF NOT EXISTS ix_vacancy_request_position_status ON hr.vacancy_requests(tenant_id,position_id,status);
CREATE TABLE IF NOT EXISTS hr.vacancies (
 id uuid PRIMARY KEY, tenant_id uuid NOT NULL, vacancy_request_id uuid NOT NULL, position_id uuid NOT NULL,
 code varchar(40) NOT NULL, title varchar(150) NOT NULL, description varchar(4000) NOT NULL,
 open_date date NOT NULL, close_date date NOT NULL, is_published boolean NOT NULL DEFAULT false, is_closed boolean NOT NULL DEFAULT false,
 created_at timestamptz NOT NULL, created_by varchar(200) NOT NULL, updated_at timestamptz NULL, updated_by varchar(200) NULL,
 CONSTRAINT ck_vacancy_dates CHECK (close_date >= open_date), CONSTRAINT uq_vacancy_tenant_code UNIQUE (tenant_id,code),
 CONSTRAINT uq_vacancy_request UNIQUE (tenant_id,vacancy_request_id), CONSTRAINT uq_vacancy_tenant_id UNIQUE (tenant_id,id),
 CONSTRAINT fk_vacancy_request FOREIGN KEY (tenant_id,vacancy_request_id) REFERENCES hr.vacancy_requests(tenant_id,id) ON DELETE RESTRICT,
 CONSTRAINT fk_vacancy_position FOREIGN KEY (tenant_id,position_id) REFERENCES hr.positions(tenant_id,id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS hr.candidates (
 id uuid PRIMARY KEY, tenant_id uuid NOT NULL, full_name varchar(200) NOT NULL, email varchar(254) NOT NULL,
 phone varchar(40) NOT NULL DEFAULT '', date_of_birth date NULL, profile_reference varchar(500) NOT NULL DEFAULT '',
 created_at timestamptz NOT NULL, created_by varchar(200) NOT NULL, updated_at timestamptz NULL, updated_by varchar(200) NULL,
 CONSTRAINT uq_candidate_tenant_email UNIQUE (tenant_id,email), CONSTRAINT uq_candidate_tenant_id UNIQUE (tenant_id,id)
);
CREATE TABLE IF NOT EXISTS hr.job_applications (
 id uuid PRIMARY KEY, tenant_id uuid NOT NULL, vacancy_id uuid NOT NULL, candidate_id uuid NOT NULL, applied_on date NOT NULL,
 stage integer NOT NULL, assessment_notes varchar(2000) NOT NULL DEFAULT '',
 created_at timestamptz NOT NULL, created_by varchar(200) NOT NULL, updated_at timestamptz NULL, updated_by varchar(200) NULL,
 CONSTRAINT uq_application_vacancy_candidate UNIQUE (tenant_id,vacancy_id,candidate_id), CONSTRAINT uq_application_tenant_id UNIQUE (tenant_id,id),
 CONSTRAINT fk_application_vacancy FOREIGN KEY (tenant_id,vacancy_id) REFERENCES hr.vacancies(tenant_id,id) ON DELETE RESTRICT,
 CONSTRAINT fk_application_candidate FOREIGN KEY (tenant_id,candidate_id) REFERENCES hr.candidates(tenant_id,id) ON DELETE RESTRICT
);
CREATE INDEX IF NOT EXISTS ix_application_vacancy_stage ON hr.job_applications(tenant_id,vacancy_id,stage);
CREATE TABLE IF NOT EXISTS hr.candidate_interviews (
 id uuid PRIMARY KEY, tenant_id uuid NOT NULL, application_id uuid NOT NULL, scheduled_at timestamptz NOT NULL,
 interviewer varchar(200) NOT NULL, location_or_link varchar(500) NOT NULL DEFAULT '', feedback varchar(2000) NOT NULL DEFAULT '', score numeric(5,2) NULL,
 created_at timestamptz NOT NULL, created_by varchar(200) NOT NULL, updated_at timestamptz NULL, updated_by varchar(200) NULL,
 CONSTRAINT ck_interview_score CHECK (score IS NULL OR score BETWEEN 0 AND 100),
 CONSTRAINT fk_interview_application FOREIGN KEY (tenant_id,application_id) REFERENCES hr.job_applications(tenant_id,id) ON DELETE RESTRICT
);
CREATE INDEX IF NOT EXISTS ix_interview_application_date ON hr.candidate_interviews(tenant_id,application_id,scheduled_at);
CREATE TABLE IF NOT EXISTS hr.job_offers (
 id uuid PRIMARY KEY, tenant_id uuid NOT NULL, application_id uuid NOT NULL, monthly_salary numeric(19,4) NOT NULL,
 currency_code varchar(3) NOT NULL, proposed_hire_date date NOT NULL, expires_on date NOT NULL, status integer NOT NULL, employee_id uuid NULL,
 created_at timestamptz NOT NULL, created_by varchar(200) NOT NULL, updated_at timestamptz NULL, updated_by varchar(200) NULL,
 CONSTRAINT uq_job_offer_application UNIQUE (tenant_id,application_id), CONSTRAINT uq_job_offer_tenant_id UNIQUE (tenant_id,id),
 CONSTRAINT ck_job_offer_dates CHECK (expires_on < proposed_hire_date),
 CONSTRAINT fk_offer_application FOREIGN KEY (tenant_id,application_id) REFERENCES hr.job_applications(tenant_id,id) ON DELETE RESTRICT,
 CONSTRAINT fk_offer_employee FOREIGN KEY (tenant_id,employee_id) REFERENCES hr.employees(tenant_id,id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS hr.onboarding_tasks (
 id uuid PRIMARY KEY, tenant_id uuid NOT NULL, employee_id uuid NOT NULL, offer_id uuid NOT NULL,
 title varchar(160) NOT NULL, owner_role varchar(80) NOT NULL, due_date date NOT NULL, status integer NOT NULL,
 created_at timestamptz NOT NULL, created_by varchar(200) NOT NULL, updated_at timestamptz NULL, updated_by varchar(200) NULL,
 CONSTRAINT fk_onboarding_employee FOREIGN KEY (tenant_id,employee_id) REFERENCES hr.employees(tenant_id,id) ON DELETE RESTRICT,
 CONSTRAINT fk_onboarding_offer FOREIGN KEY (tenant_id,offer_id) REFERENCES hr.job_offers(tenant_id,id) ON DELETE RESTRICT
);
CREATE INDEX IF NOT EXISTS ix_onboarding_employee_status_due ON hr.onboarding_tasks(tenant_id,employee_id,status,due_date);

DO $$ DECLARE table_name text; BEGIN
 FOREACH table_name IN ARRAY ARRAY['vacancy_requests','vacancies','candidates','job_applications','candidate_interviews','job_offers','onboarding_tasks'] LOOP
  EXECUTE format('ALTER TABLE hr.%I ENABLE ROW LEVEL SECURITY', table_name);
  EXECUTE format('ALTER TABLE hr.%I FORCE ROW LEVEL SECURITY', table_name);
  IF NOT EXISTS (SELECT 1 FROM pg_policies p WHERE p.schemaname='hr' AND p.tablename=table_name AND p.policyname='tenant_isolation') THEN
   EXECUTE format('CREATE POLICY tenant_isolation ON hr.%I USING (NULLIF(current_setting(''app.tenant_id'', true), '''') IS NULL OR tenant_id = NULLIF(current_setting(''app.tenant_id'', true), '''')::uuid) WITH CHECK (NULLIF(current_setting(''app.tenant_id'', true), '''') IS NULL OR tenant_id = NULLIF(current_setting(''app.tenant_id'', true), '''')::uuid)', table_name);
  END IF;
 END LOOP;
END $$;
COMMIT;
