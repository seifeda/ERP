using System.Text.Json;
using ERP.SharedKernel.Abstractions;
using Microsoft.Extensions.Caching.Distributed;

namespace ERP.BuildingBlocks.Caching;

public sealed class CacheOptions
{
    public const string SectionName = "Cache";
    public string Provider { get; set; } = "Memory"; // Memory | Redis
    public string RedisConnectionString { get; set; } = "localhost:6379";
    public string InstanceName { get; set; } = "erp:";
}

public sealed class DistributedCacheService(IDistributedCache cache) : ICacheService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan DefaultTtl = TimeSpan.FromMinutes(5);

    public async Task<T?> GetAsync<T>(string key, CancellationToken ct = default)
    {
        var bytes = await cache.GetAsync(key, ct);
        if (bytes is null || bytes.Length == 0)
        {
            return default;
        }

        return JsonSerializer.Deserialize<T>(bytes, JsonOptions);
    }

    public async Task SetAsync<T>(string key, T value, TimeSpan? ttl = null, CancellationToken ct = default)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions);
        var options = new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = ttl ?? DefaultTtl
        };

        await cache.SetAsync(key, bytes, options, ct);
    }

    public Task RemoveAsync(string key, CancellationToken ct = default) =>
        cache.RemoveAsync(key, ct);

    public async Task<T> GetOrCreateAsync<T>(
        string key,
        Func<CancellationToken, Task<T>> factory,
        TimeSpan? ttl = null,
        CancellationToken ct = default)
    {
        var existing = await GetAsync<T>(key, ct);
        if (existing is not null)
        {
            return existing;
        }

        var created = await factory(ct);
        if (created is not null)
        {
            await SetAsync(key, created, ttl, ct);
        }

        return created;
    }
}
