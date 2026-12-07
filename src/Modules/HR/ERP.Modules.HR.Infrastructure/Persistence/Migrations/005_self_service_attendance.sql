-- Employee account binding and company attendance clock windows. Apply after 004_recruitment_onboarding.sql.
BEGIN;
ALTER TABLE hr.employees ADD COLUMN IF NOT EXISTS identity_user_id varchar(200) NULL;
CREATE UNIQUE INDEX IF NOT EXISTS uq_employees_tenant_identity_user
    ON hr.employees(tenant_id, identity_user_id) WHERE identity_user_id IS NOT NULL;

CREATE TABLE IF NOT EXISTS hr.attendance_policies (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, time_zone_id varchar(80) NOT NULL,
    clock_in_opens_minutes_before_shift integer NOT NULL,
    clock_in_closes_minutes_after_shift_start integer NOT NULL,
    clock_out_opens_minutes_before_shift_end integer NOT NULL,
    clock_out_closes_minutes_after_shift_end integer NOT NULL,
    created_at timestamptz NOT NULL, created_by varchar(200) NOT NULL, updated_at timestamptz NULL, updated_by varchar(200) NULL,
    CONSTRAINT uq_attendance_policy_tenant UNIQUE (tenant_id),
    CONSTRAINT ck_attendance_policy_windows CHECK (
        clock_in_opens_minutes_before_shift BETWEEN 0 AND 720 AND
        clock_in_closes_minutes_after_shift_start BETWEEN 0 AND 720 AND
        clock_out_opens_minutes_before_shift_end BETWEEN 0 AND 720 AND
        clock_out_closes_minutes_after_shift_end BETWEEN 0 AND 720)
);
ALTER TABLE hr.attendance_policies ENABLE ROW LEVEL SECURITY;
ALTER TABLE hr.attendance_policies FORCE ROW LEVEL SECURITY;
DO $$ BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_policies p WHERE p.schemaname='hr' AND p.tablename='attendance_policies' AND p.policyname='tenant_isolation') THEN
        CREATE POLICY tenant_isolation ON hr.attendance_policies
        USING (NULLIF(current_setting('app.tenant_id', true), '') IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
        WITH CHECK (NULLIF(current_setting('app.tenant_id', true), '') IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
    END IF;
END $$;
COMMIT;
