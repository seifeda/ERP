CREATE TABLE IF NOT EXISTS hr.performance_reviews (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, employee_id uuid NOT NULL, review_period varchar(32) NOT NULL,
    reviewer_name varchar(150) NOT NULL, rating numeric(4,2) NOT NULL, goals_summary varchar(500) NOT NULL, feedback varchar(1000) NULL,
    created_at timestamptz NOT NULL DEFAULT now(), created_by varchar(128) NOT NULL DEFAULT '', updated_at timestamptz NULL, updated_by varchar(128) NULL
);
ALTER TABLE hr.performance_reviews ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_performance_reviews ON hr.performance_reviews;
CREATE POLICY tenant_isolation_performance_reviews ON hr.performance_reviews USING (tenant_id = current_setting('app.current_tenant', true)::uuid);

CREATE TABLE IF NOT EXISTS hr.training_enrollments (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, employee_id uuid NOT NULL, course_name varchar(200) NOT NULL,
    provider varchar(150) NOT NULL, completed_on date NULL, status integer NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(), created_by varchar(128) NOT NULL DEFAULT '', updated_at timestamptz NULL, updated_by varchar(128) NULL
);
ALTER TABLE hr.training_enrollments ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_training_enrollments ON hr.training_enrollments;
CREATE POLICY tenant_isolation_training_enrollments ON hr.training_enrollments USING (tenant_id = current_setting('app.current_tenant', true)::uuid);

CREATE TABLE IF NOT EXISTS hr.benefit_enrollments (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, employee_id uuid NOT NULL, plan_name varchar(150) NOT NULL,
    employer_contribution numeric(19,4) NOT NULL, employee_contribution numeric(19,4) NOT NULL, effective_date date NOT NULL, is_active boolean NOT NULL DEFAULT true,
    created_at timestamptz NOT NULL DEFAULT now(), created_by varchar(128) NOT NULL DEFAULT '', updated_at timestamptz NULL, updated_by varchar(128) NULL
);
ALTER TABLE hr.benefit_enrollments ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_benefit_enrollments ON hr.benefit_enrollments;
CREATE POLICY tenant_isolation_benefit_enrollments ON hr.benefit_enrollments USING (tenant_id = current_setting('app.current_tenant', true)::uuid);
