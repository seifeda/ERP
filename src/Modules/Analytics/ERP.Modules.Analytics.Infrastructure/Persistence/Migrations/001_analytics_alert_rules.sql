CREATE TABLE IF NOT EXISTS analytics.kpi_alert_rules (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, metric_key varchar(80) NOT NULL, min_threshold numeric(19,4) NULL,
    max_threshold numeric(19,4) NULL, severity varchar(32) NOT NULL, is_active boolean NOT NULL DEFAULT true,
    created_at timestamptz NOT NULL DEFAULT now(), created_by varchar(128) NOT NULL DEFAULT '', updated_at timestamptz NULL, updated_by varchar(128) NULL
);
ALTER TABLE analytics.kpi_alert_rules ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_kpi_alert_rules ON analytics.kpi_alert_rules;
CREATE POLICY tenant_isolation_kpi_alert_rules ON analytics.kpi_alert_rules USING (tenant_id = current_setting('app.current_tenant', true)::uuid);
