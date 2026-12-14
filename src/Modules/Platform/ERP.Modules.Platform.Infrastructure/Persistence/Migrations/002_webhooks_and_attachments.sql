CREATE TABLE IF NOT EXISTS platform.webhook_deliveries (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, webhook_id uuid NOT NULL, event_type varchar(150) NOT NULL,
    target_url varchar(500) NOT NULL, payload_json varchar(4000) NOT NULL, hmac_signature varchar(128) NOT NULL,
    status varchar(32) NOT NULL, dispatched_at timestamptz NOT NULL, created_at timestamptz NOT NULL DEFAULT now()
);
ALTER TABLE platform.webhook_deliveries ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_webhook_deliveries ON platform.webhook_deliveries;
CREATE POLICY tenant_isolation_webhook_deliveries ON platform.webhook_deliveries USING (tenant_id = current_setting('app.current_tenant', true)::uuid);

CREATE TABLE IF NOT EXISTS platform.document_attachments (
    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, module varchar(64) NOT NULL, entity_id uuid NOT NULL,
    file_name varchar(260) NOT NULL, content_type varchar(120) NOT NULL, storage_key varchar(500) NOT NULL, size_bytes bigint NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(), created_by varchar(128) NOT NULL DEFAULT '', updated_at timestamptz NULL, updated_by varchar(128) NULL
);
ALTER TABLE platform.document_attachments ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_document_attachments ON platform.document_attachments;
CREATE POLICY tenant_isolation_document_attachments ON platform.document_attachments USING (tenant_id = current_setting('app.current_tenant', true)::uuid);
