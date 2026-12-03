using System.Collections.Concurrent;
using ERP.SharedKernel.Abstractions;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace ERP.BuildingBlocks.Persistence;

public sealed class PostgresAdvisoryLockProvider(IConfiguration configuration) : IDistributedLockProvider
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> InMemoryLocks = new();

    public async Task<IAsyncDisposable?> TryAcquireAsync(
        string resourceKey,
        TimeSpan expiry,
        CancellationToken ct = default)
    {
        var provider = configuration["Database:Provider"] ?? "PostgreSQL";
        var connectionString = configuration.GetConnectionString("Database");

        if (!provider.Equals("PostgreSQL", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(connectionString))
        {
            var sem = InMemoryLocks.GetOrAdd(resourceKey, _ => new SemaphoreSlim(1, 1));
            var acquired = await sem.WaitAsync(TimeSpan.FromMilliseconds(250), ct);
            return acquired ? new SemaphoreLease(sem) : null;
        }

        var lockId = ComputeStableLockId(resourceKey);
        var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT pg_try_advisory_lock(@id);";
        cmd.Parameters.AddWithValue("id", lockId);
        var result = (bool)(await cmd.ExecuteScalarAsync(ct) ?? false);
        if (!result)
        {
            await conn.DisposeAsync();
            return null;
        }

        return new PostgresLockLease(conn, lockId);
    }

    private static long ComputeStableLockId(string key)
    {
        unchecked
        {
            long hash = 17;
            foreach (var c in key)
            {
                hash = hash * 31 + c;
            }

            return hash;
        }
    }

    private sealed class SemaphoreLease(SemaphoreSlim semaphore) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            semaphore.Release();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class PostgresLockLease(NpgsqlConnection connection, long lockId) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                await using var cmd = connection.CreateCommand();
                cmd.CommandText = "SELECT pg_advisory_unlock(@id);";
                cmd.Parameters.AddWithValue("id", lockId);
                await cmd.ExecuteNonQueryAsync();
            }
            finally
            {
                await connection.DisposeAsync();
            }
        }
    }
}
