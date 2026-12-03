using Microsoft.EntityFrameworkCore.Migrations;

namespace ERP.BuildingBlocks.Persistence;

public static class MigrationBuilderExtensions
{
    /// <summary>
    /// Enables PostgreSQL Row-Level Security on <paramref name="schema"/>.<paramref name="table"/>
    /// scoped to <c>current_setting('app.tenant_id', true)::uuid</c>.
    /// </summary>
    public static void EnableTenantRowLevelSecurity(
        this MigrationBuilder migrationBuilder,
        string schema,
        string table)
    {
        migrationBuilder.Sql($"""
            ALTER TABLE "{schema}"."{table}" ENABLE ROW LEVEL SECURITY;
            ALTER TABLE "{schema}"."{table}" FORCE ROW LEVEL SECURITY;
            DROP POLICY IF EXISTS tenant_isolation ON "{schema}"."{table}";
            CREATE POLICY tenant_isolation ON "{schema}"."{table}"
                USING (
                    NULLIF(current_setting('app.tenant_id', true), '') IS NULL
                    OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid
                )
                WITH CHECK (
                    NULLIF(current_setting('app.tenant_id', true), '') IS NULL
                    OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid
                );
            """);
    }
}
