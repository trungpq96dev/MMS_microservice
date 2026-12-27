using System.Collections.Concurrent;

namespace MMS.BuildingBlocks;

/// <summary>
/// Fallback cache trong bộ nhớ khi Redis:Enabled = false (local không Docker / test).
/// Giữ đúng ngữ nghĩa TTL và Remove để hành vi cache hit/evict nhất quán ở mọi môi trường.
/// </summary>
public sealed class InMemoryCacheService : ICacheService
{
    private readonly ConcurrentDictionary<string, CacheEntry> _store = new(StringComparer.Ordinal);
    private readonly IDateTimeProvider _clock;

    public InMemoryCacheService(IDateTimeProvider clock) => _clock = clock;

    public async Task<T> GetOrCreateAsync<T>(
        string key,
        TimeSpan ttl,
        Func<CancellationToken, Task<T>> factory,
        CancellationToken ct = default)
    {
        var now = _clock.UtcNow;

        if (_store.TryGetValue(key, out var entry) && entry.ExpiresAtUtc > now && entry.Value is T hit)
        {
            return hit;
        }

        var value = await factory(ct);

        if (value is not null && ttl > TimeSpan.Zero)
        {
            _store[key] = new CacheEntry(value, now.Add(ttl));
        }

        return value;
    }

    public Task<byte[]> GetBytesOrCreateAsync(
        string key,
        TimeSpan ttl,
        Func<CancellationToken, Task<byte[]>> factory,
        CancellationToken ct = default) =>
        GetOrCreateAsync(key, ttl, factory, ct);

    public Task RemoveAsync(string key, CancellationToken ct = default)
    {
        _store.TryRemove(key, out _);
        return Task.CompletedTask;
    }

    public Task RemoveManyAsync(IEnumerable<string> keys, CancellationToken ct = default)
    {
        foreach (var key in keys)
        {
            _store.TryRemove(key, out _);
        }

        return Task.CompletedTask;
    }

    private sealed record CacheEntry(object Value, DateTime ExpiresAtUtc);
}
