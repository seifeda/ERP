namespace ERP.SharedKernel.Abstractions;

public interface ITenantContext
{
    Guid TenantId { get; }
    string TenantCode { get; }
    bool HasTenant { get; }
}

public interface ICurrentUser
{
    string UserId { get; }
    string DisplayName { get; }
    string Email { get; }
    bool IsAuthenticated { get; }
    IReadOnlySet<string> Permissions { get; }
    bool HasPermission(string permission);
}

public interface IDateTimeProvider
{
    DateTimeOffset UtcNow { get; }
    DateOnly TodayUtc { get; }
}

public interface IDistributedLockProvider
{
    Task<IAsyncDisposable?> TryAcquireAsync(string resourceKey, TimeSpan expiry, CancellationToken ct = default);
}

public interface ICacheService
{
    Task<T?> GetAsync<T>(string key, CancellationToken ct = default);
    Task SetAsync<T>(string key, T value, TimeSpan? ttl = null, CancellationToken ct = default);
    Task RemoveAsync(string key, CancellationToken ct = default);
    Task<T> GetOrCreateAsync<T>(string key, Func<CancellationToken, Task<T>> factory, TimeSpan? ttl = null, CancellationToken ct = default);
}

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize)
{
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
    public bool HasPrevious => Page > 1;
    public bool HasNext => Page < TotalPages;
}
