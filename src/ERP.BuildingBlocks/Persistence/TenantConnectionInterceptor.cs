using System.Data.Common;
using ERP.SharedKernel.Abstractions;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace ERP.BuildingBlocks.Persistence;

public sealed class TenantConnectionInterceptor(ITenantContext tenantContext) : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        if (connection is NpgsqlConnection npgsql && tenantContext.HasTenant)
        {
            using var cmd = npgsql.CreateCommand();
            cmd.CommandText = "SELECT set_config('app.tenant_id', @tenantId, false);";
            cmd.Parameters.AddWithValue("tenantId", tenantContext.TenantId.ToString());
            cmd.ExecuteNonQuery();
        }

        base.ConnectionOpened(connection, eventData);
    }

    public override async Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        if (connection is NpgsqlConnection npgsql && tenantContext.HasTenant)
        {
            await using var cmd = npgsql.CreateCommand();
            cmd.CommandText = "SELECT set_config('app.tenant_id', @tenantId, false);";
            cmd.Parameters.AddWithValue("tenantId", tenantContext.TenantId.ToString());
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }

        await base.ConnectionOpenedAsync(connection, eventData, cancellationToken);
    }
}
