CREATE TABLE IF NOT EXISTS support.knowledge_articles (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, code varchar(32) NOT NULL, title varchar(200) NOT NULL,
    category varchar(80) NOT NULL, body varchar(4000) NOT NULL, is_published boolean NOT NULL DEFAULT true,
    created_at timestamptz NOT NULL DEFAULT now(), created_by varchar(128) NOT NULL DEFAULT '', updated_at timestamptz NULL, updated_by varchar(128) NULL
);
ALTER TABLE support.knowledge_articles ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_knowledge_articles ON support.knowledge_articles;
CREATE POLICY tenant_isolation_knowledge_articles ON support.knowledge_articles USING (tenant_id = current_setting('app.current_tenant', true)::uuid);

CREATE TABLE IF NOT EXISTS support.warranties (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, serial_number varchar(100) NOT NULL, customer_name varchar(200) NOT NULL,
    product_name varchar(200) NOT NULL, start_date date NOT NULL, end_date date NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(), created_by varchar(128) NOT NULL DEFAULT '', updated_at timestamptz NULL, updated_by varchar(128) NULL
);
ALTER TABLE support.warranties ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_warranties ON support.warranties;
CREATE POLICY tenant_isolation_warranties ON support.warranties USING (tenant_id = current_setting('app.current_tenant', true)::uuid);

CREATE TABLE IF NOT EXISTS support.field_service_dispatches (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, dispatch_number varchar(40) NOT NULL, ticket_id uuid NULL,
    customer_name varchar(200) NOT NULL, technician_name varchar(150) NOT NULL, site_address varchar(300) NOT NULL,
    scheduled_date date NOT NULL, status integer NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(), created_by varchar(128) NOT NULL DEFAULT '', updated_at timestamptz NULL, updated_by varchar(128) NULL
);
ALTER TABLE support.field_service_dispatches ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_field_service_dispatches ON support.field_service_dispatches;
CREATE POLICY tenant_isolation_field_service_dispatches ON support.field_service_dispatches USING (tenant_id = current_setting('app.current_tenant', true)::uuid);
