-- Phase 3 HR leave, attendance, shift, overtime, and flexible-work storage.
-- Apply after 002_employee_records.sql.
BEGIN;

CREATE TABLE IF NOT EXISTS hr.leave_requests (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, employee_id uuid NOT NULL, leave_type varchar(40) NOT NULL,
    start_date date NOT NULL, end_date date NOT NULL, status integer NOT NULL DEFAULT 0,
    created_at timestamptz NOT NULL, created_by varchar(200) NOT NULL, updated_at timestamptz NULL, updated_by varchar(200) NULL,
    CONSTRAINT ck_leave_request_dates CHECK (end_date >= start_date),
    CONSTRAINT fk_leave_request_employee FOREIGN KEY (tenant_id, employee_id) REFERENCES hr.employees(tenant_id, id) ON DELETE RESTRICT
);
CREATE INDEX IF NOT EXISTS ix_leave_requests_tenant_employee_dates ON hr.leave_requests(tenant_id, employee_id, start_date, end_date);

CREATE TABLE IF NOT EXISTS hr.leave_balances (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, employee_id uuid NOT NULL, leave_type varchar(40) NOT NULL, year integer NOT NULL,
    entitled_days numeric(8,2) NOT NULL, used_days numeric(8,2) NOT NULL DEFAULT 0, carried_days numeric(8,2) NOT NULL DEFAULT 0,
    created_at timestamptz NOT NULL, created_by varchar(200) NOT NULL, updated_at timestamptz NULL, updated_by varchar(200) NULL,
    CONSTRAINT ck_leave_balance_nonnegative CHECK (entitled_days >= 0 AND used_days >= 0 AND carried_days >= 0),
    CONSTRAINT uq_leave_balance_tenant_employee_type_year UNIQUE (tenant_id, employee_id, leave_type, year),
    CONSTRAINT fk_leave_balance_employee FOREIGN KEY (tenant_id, employee_id) REFERENCES hr.employees(tenant_id, id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS hr.attendance_records (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, employee_id uuid NOT NULL, work_date date NOT NULL,
    clock_in_at timestamptz NOT NULL, clock_out_at timestamptz NULL,
    clock_in_latitude numeric(9,6) NULL, clock_in_longitude numeric(9,6) NULL, clock_out_latitude numeric(9,6) NULL, clock_out_longitude numeric(9,6) NULL,
    source varchar(16) NOT NULL, external_event_id varchar(160) NULL, status varchar(24) NOT NULL DEFAULT 'Present',
    created_at timestamptz NOT NULL, created_by varchar(200) NOT NULL, updated_at timestamptz NULL, updated_by varchar(200) NULL,
    CONSTRAINT ck_attendance_coordinates CHECK ((clock_in_latitude IS NULL AND clock_in_longitude IS NULL) OR (clock_in_latitude BETWEEN -90 AND 90 AND clock_in_longitude BETWEEN -180 AND 180)),
    CONSTRAINT ck_attendance_checkout_coordinates CHECK ((clock_out_latitude IS NULL AND clock_out_longitude IS NULL) OR (clock_out_latitude BETWEEN -90 AND 90 AND clock_out_longitude BETWEEN -180 AND 180)),
    CONSTRAINT ck_attendance_time CHECK (clock_out_at IS NULL OR clock_out_at >= clock_in_at),
    CONSTRAINT uq_attendance_employee_date UNIQUE (tenant_id, employee_id, work_date),
    CONSTRAINT fk_attendance_employee FOREIGN KEY (tenant_id, employee_id) REFERENCES hr.employees(tenant_id, id) ON DELETE RESTRICT
);
CREATE UNIQUE INDEX IF NOT EXISTS uq_attendance_external_event ON hr.attendance_records(tenant_id, external_event_id) WHERE external_event_id IS NOT NULL;
CREATE TABLE IF NOT EXISTS hr.shift_patterns (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, name varchar(100) NOT NULL, start_time time NOT NULL, end_time time NOT NULL,
    weekday_mask integer NOT NULL, break_minutes numeric(8,2) NOT NULL DEFAULT 0, is_active boolean NOT NULL DEFAULT true,
    created_at timestamptz NOT NULL, created_by varchar(200) NOT NULL, updated_at timestamptz NULL, updated_by varchar(200) NULL,
    CONSTRAINT ck_shift_pattern_valid CHECK (start_time <> end_time AND weekday_mask BETWEEN 1 AND 127 AND break_minutes >= 0),
    CONSTRAINT uq_shift_pattern_tenant_name UNIQUE (tenant_id, name), CONSTRAINT uq_shift_pattern_tenant_id UNIQUE (tenant_id, id)
);
CREATE TABLE IF NOT EXISTS hr.shift_assignments (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, employee_id uuid NOT NULL, shift_pattern_id uuid NOT NULL,
    effective_from date NOT NULL, effective_to date NULL,
    created_at timestamptz NOT NULL, created_by varchar(200) NOT NULL, updated_at timestamptz NULL, updated_by varchar(200) NULL,
    CONSTRAINT ck_shift_assignment_dates CHECK (effective_to IS NULL OR effective_to >= effective_from),
    CONSTRAINT fk_shift_assignment_employee FOREIGN KEY (tenant_id, employee_id) REFERENCES hr.employees(tenant_id, id) ON DELETE RESTRICT,
    CONSTRAINT fk_shift_assignment_pattern FOREIGN KEY (tenant_id, shift_pattern_id) REFERENCES hr.shift_patterns(tenant_id, id) ON DELETE RESTRICT
);
CREATE INDEX IF NOT EXISTS ix_shift_assignments_tenant_employee_date ON hr.shift_assignments(tenant_id, employee_id, effective_from);
CREATE TABLE IF NOT EXISTS hr.shift_swap_requests (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, requesting_employee_id uuid NOT NULL, partner_employee_id uuid NOT NULL,
    work_date date NOT NULL, reason varchar(1000) NOT NULL, status varchar(16) NOT NULL,
    created_at timestamptz NOT NULL, created_by varchar(200) NOT NULL, updated_at timestamptz NULL, updated_by varchar(200) NULL,
    CONSTRAINT ck_shift_swap_employees CHECK (requesting_employee_id <> partner_employee_id),
    CONSTRAINT fk_shift_swap_requester FOREIGN KEY (tenant_id, requesting_employee_id) REFERENCES hr.employees(tenant_id, id) ON DELETE RESTRICT,
    CONSTRAINT fk_shift_swap_partner FOREIGN KEY (tenant_id, partner_employee_id) REFERENCES hr.employees(tenant_id, id) ON DELETE RESTRICT
);
CREATE INDEX IF NOT EXISTS ix_shift_swap_tenant_date ON hr.shift_swap_requests(tenant_id, work_date, status);
CREATE TABLE IF NOT EXISTS hr.overtime_requests (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, employee_id uuid NOT NULL, work_date date NOT NULL,
    hours numeric(8,2) NOT NULL, rate_multiplier numeric(5,2) NOT NULL, status varchar(16) NOT NULL, reason varchar(1000) NOT NULL,
    created_at timestamptz NOT NULL, created_by varchar(200) NOT NULL, updated_at timestamptz NULL, updated_by varchar(200) NULL,
    CONSTRAINT ck_overtime_valid CHECK (hours > 0 AND hours <= 24 AND rate_multiplier BETWEEN 1 AND 5),
    CONSTRAINT fk_overtime_employee FOREIGN KEY (tenant_id, employee_id) REFERENCES hr.employees(tenant_id, id) ON DELETE RESTRICT
);
CREATE INDEX IF NOT EXISTS ix_overtime_tenant_employee_date ON hr.overtime_requests(tenant_id, employee_id, work_date);
CREATE TABLE IF NOT EXISTS hr.flexible_work_arrangements (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, employee_id uuid NOT NULL, type varchar(24) NOT NULL,
    start_date date NOT NULL, end_date date NULL, notes varchar(1000) NOT NULL DEFAULT '', is_approved boolean NOT NULL DEFAULT false, is_rejected boolean NOT NULL DEFAULT false,
    created_at timestamptz NOT NULL, created_by varchar(200) NOT NULL, updated_at timestamptz NULL, updated_by varchar(200) NULL,
    CONSTRAINT ck_flexible_work_dates CHECK (end_date IS NULL OR end_date >= start_date),
    CONSTRAINT fk_flexible_work_employee FOREIGN KEY (tenant_id, employee_id) REFERENCES hr.employees(tenant_id, id) ON DELETE RESTRICT
);
CREATE INDEX IF NOT EXISTS ix_flexible_work_tenant_employee_date ON hr.flexible_work_arrangements(tenant_id, employee_id, start_date);

DO $$ DECLARE table_name text; BEGIN
    FOREACH table_name IN ARRAY ARRAY['leave_requests','leave_balances','attendance_records','shift_patterns','shift_assignments','shift_swap_requests','overtime_requests','flexible_work_arrangements'] LOOP
        EXECUTE format('ALTER TABLE hr.%I ENABLE ROW LEVEL SECURITY', table_name);
        EXECUTE format('ALTER TABLE hr.%I FORCE ROW LEVEL SECURITY', table_name);
        IF NOT EXISTS (SELECT 1 FROM pg_policies p WHERE p.schemaname='hr' AND p.tablename=table_name AND p.policyname='tenant_isolation') THEN
            EXECUTE format('CREATE POLICY tenant_isolation ON hr.%I USING (NULLIF(current_setting(''app.tenant_id'', true), '''') IS NULL OR tenant_id = NULLIF(current_setting(''app.tenant_id'', true), '''')::uuid) WITH CHECK (NULLIF(current_setting(''app.tenant_id'', true), '''') IS NULL OR tenant_id = NULLIF(current_setting(''app.tenant_id'', true), '''')::uuid)', table_name);
        END IF;
    END LOOP;
END $$;
COMMIT;
