CREATE TABLE IF NOT EXISTS finance.tax_codes (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    code varchar(32) NOT NULL,
    name varchar(150) NOT NULL,
    rate_percent numeric(9, 4) NOT NULL,
    scope integer NOT NULL,
    is_active boolean NOT NULL DEFAULT true,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NOT NULL DEFAULT '',
    updated_at timestamptz NULL,
    updated_by varchar(128) NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_finance_tax_codes_tenant_code ON finance.tax_codes (tenant_id, code);
ALTER TABLE finance.tax_codes ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_tax_codes ON finance.tax_codes;
CREATE POLICY tenant_isolation_tax_codes ON finance.tax_codes USING (tenant_id = current_setting('app.current_tenant', true)::uuid);

CREATE TABLE IF NOT EXISTS finance.budget_lines (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    fiscal_year integer NOT NULL,
    account_id uuid NOT NULL,
    cost_center_code varchar(40) NOT NULL,
    budget_amount numeric(19, 4) NOT NULL,
    notes varchar(300) NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NOT NULL DEFAULT '',
    updated_at timestamptz NULL,
    updated_by varchar(128) NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_finance_budget_lines_key ON finance.budget_lines (tenant_id, fiscal_year, account_id, cost_center_code);
ALTER TABLE finance.budget_lines ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_budget_lines ON finance.budget_lines;
CREATE POLICY tenant_isolation_budget_lines ON finance.budget_lines USING (tenant_id = current_setting('app.current_tenant', true)::uuid);

CREATE TABLE IF NOT EXISTS finance.exchange_rates (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    from_currency varchar(3) NOT NULL,
    to_currency varchar(3) NOT NULL,
    effective_date date NOT NULL,
    rate numeric(19, 6) NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NOT NULL DEFAULT '',
    updated_at timestamptz NULL,
    updated_by varchar(128) NULL
);
CREATE INDEX IF NOT EXISTS ix_finance_exchange_rates_pair ON finance.exchange_rates (tenant_id, from_currency, to_currency, effective_date);
ALTER TABLE finance.exchange_rates ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS tenant_isolation_exchange_rates ON finance.exchange_rates;
CREATE POLICY tenant_isolation_exchange_rates ON finance.exchange_rates USING (tenant_id = current_setting('app.current_tenant', true)::uuid);
