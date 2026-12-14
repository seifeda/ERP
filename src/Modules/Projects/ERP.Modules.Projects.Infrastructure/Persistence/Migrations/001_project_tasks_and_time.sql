CREATE TABLE IF NOT EXISTS projects.tasks (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, project_id uuid NOT NULL, title varchar(200) NOT NULL,
    assignee_name varchar(150) NOT NULL, planned_hours numeric(10,2) NOT NULL, status integer NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(), created_by varchar(128) NOT NULL DEFAULT '', updated_at timestamptz NULL, updated_by varchar(128) NULL
);
ALTER TABLE projects.tasks ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_tasks ON projects.tasks;
CREATE POLICY tenant_isolation_tasks ON projects.tasks USING (tenant_id = current_setting('app.current_tenant', true)::uuid);

CREATE TABLE IF NOT EXISTS projects.time_entries (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, project_id uuid NOT NULL, task_id uuid NULL, resource_name varchar(150) NOT NULL,
    work_date date NOT NULL, hours numeric(10,2) NOT NULL, hourly_rate numeric(19,4) NOT NULL, is_billable boolean NOT NULL DEFAULT true, is_billed boolean NOT NULL DEFAULT false,
    created_at timestamptz NOT NULL DEFAULT now(), created_by varchar(128) NOT NULL DEFAULT '', updated_at timestamptz NULL, updated_by varchar(128) NULL
);
ALTER TABLE projects.time_entries ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_time_entries ON projects.time_entries;
CREATE POLICY tenant_isolation_time_entries ON projects.time_entries USING (tenant_id = current_setting('app.current_tenant', true)::uuid);
