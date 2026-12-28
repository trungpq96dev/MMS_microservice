using Microsoft.Extensions.Options;

namespace MMS.MasterData.Features.Lookups;

/// <summary>
/// Danh mục nhỏ để đổ dropdown trên Frontend (spec 3.3).
/// Được cache trên Redis (Cache-Aside, QĐ-39) vì đọc rất nhiều nhưng hiếm khi thay đổi.
/// </summary>
public sealed class LookupService
{
    private readonly ILookupRepository _lookups;
    private readonly ICacheService     _cache;
    private readonly TimeSpan          _ttl;

    public LookupService(
        ILookupRepository lookups,
        ICacheService cache,
        IOptions<RedisOptions> redisOptions)
    {
        _lookups = lookups;
        _cache   = cache;
        _ttl     = TimeSpan.FromSeconds(Math.Max(10, redisOptions.Value.LookupTtlSeconds));
    }

    public Task<IReadOnlyList<LookupItemDto>> GetCategoriesAsync(CancellationToken cancellationToken = default) =>
        _cache.GetOrCreateAsync<IReadOnlyList<LookupItemDto>>(
            CacheKeys.Categories,
            _ttl,
            async ct => (await _lookups.GetCategoriesAsync(ct))
                .Select(x => new LookupItemDto(x.Id, x.Code, x.Name))
                .ToList(),
            cancellationToken);

    public Task<IReadOnlyList<LookupItemDto>> GetUnitsOfMeasureAsync(CancellationToken cancellationToken = default) =>
        _cache.GetOrCreateAsync<IReadOnlyList<LookupItemDto>>(
            CacheKeys.Units,
            _ttl,
            async ct => (await _lookups.GetUnitsOfMeasureAsync(ct))
                .Select(x => new LookupItemDto(x.Id, x.Code, x.Name))
                .ToList(),
            cancellationToken);

    public Task<IReadOnlyList<LookupItemDto>> GetSuppliersAsync(CancellationToken cancellationToken = default) =>
        _cache.GetOrCreateAsync<IReadOnlyList<LookupItemDto>>(
            CacheKeys.Suppliers,
            _ttl,
            async ct => (await _lookups.GetSuppliersAsync(ct))
                .Select(x => new LookupItemDto(x.Id, x.Code, x.Name))
                .ToList(),
            cancellationToken);

    public Task<IReadOnlyDictionary<string, string>> GetSystemConfigAsync(CancellationToken cancellationToken = default) =>
        _cache.GetOrCreateAsync(
            CacheKeys.SystemConfig,
            _ttl,
            ct => _lookups.GetSystemConfigAsync(ct),
            cancellationToken);
}
