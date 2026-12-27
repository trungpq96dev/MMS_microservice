using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace MMS.BuildingBlocks;

/// <summary>
/// Cache-Aside trên Redis (QĐ-39). Nếu Redis tạm mất kết nối, dịch vụ fail-open:
/// ghi warning và đọc thẳng từ DB để hệ thống kho không bao giờ dừng vì lớp cache.
/// </summary>
public sealed class RedisCacheService : ICacheService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly RedisConnectionProvider _provider;
    private readonly RedisOptions _options;
    private readonly ILogger<RedisCacheService> _logger;

    public RedisCacheService(
        RedisConnectionProvider provider,
        IOptions<RedisOptions> options,
        ILogger<RedisCacheService> logger)
    {
        _provider = provider;
        _options  = options.Value;
        _logger   = logger;
    }

    public async Task<T> GetOrCreateAsync<T>(
        string key,
        TimeSpan ttl,
        Func<CancellationToken, Task<T>> factory,
        CancellationToken ct = default)
    {
        var fullKey = FullKey(key);
        var db      = await _provider.GetDatabaseAsync(ct);

        if (db is not null)
        {
            try
            {
                var cached = await db.StringGetAsync(fullKey);
                if (cached.HasValue)
                {
                    var deserialized = JsonSerializer.Deserialize<T>(cached.ToString(), JsonOptions);
                    if (deserialized is not null)
                    {
                        return deserialized;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Đọc Redis cache lỗi cho khóa {Key}; đọc thẳng từ DB.", fullKey);
            }
        }

        var value = await factory(ct);

        if (db is not null && value is not null)
        {
            try
            {
                var json = JsonSerializer.Serialize(value, JsonOptions);
                await db.StringSetAsync(fullKey, json, ttl);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Ghi Redis cache lỗi cho khóa {Key}.", fullKey);
            }
        }

        return value;
    }

    public async Task<byte[]> GetBytesOrCreateAsync(
        string key,
        TimeSpan ttl,
        Func<CancellationToken, Task<byte[]>> factory,
        CancellationToken ct = default)
    {
        var fullKey = FullKey(key);
        var db      = await _provider.GetDatabaseAsync(ct);

        if (db is not null)
        {
            try
            {
                var cached = await db.StringGetAsync(fullKey);
                if (cached.HasValue)
                {
                    return (byte[])cached!;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Đọc Redis byte cache lỗi cho khóa {Key}.", fullKey);
            }
        }

        var bytes = await factory(ct);

        if (db is not null && bytes.Length > 0)
        {
            try
            {
                await db.StringSetAsync(fullKey, bytes, ttl);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Ghi Redis byte cache lỗi cho khóa {Key}.", fullKey);
            }
        }

        return bytes;
    }

    public async Task RemoveAsync(string key, CancellationToken ct = default)
    {
        var db = await _provider.GetDatabaseAsync(ct);
        if (db is null)
        {
            return;
        }

        try
        {
            await db.KeyDeleteAsync(FullKey(key));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Xóa Redis cache lỗi cho khóa {Key}.", key);
        }
    }

    public async Task RemoveManyAsync(IEnumerable<string> keys, CancellationToken ct = default)
    {
        var db = await _provider.GetDatabaseAsync(ct);
        if (db is null)
        {
            return;
        }

        var redisKeys = keys.Select(k => (RedisKey)FullKey(k)).ToArray();
        if (redisKeys.Length == 0)
        {
            return;
        }

        try
        {
            await db.KeyDeleteAsync(redisKeys);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Xóa lô Redis cache lỗi ({Count} khóa).", redisKeys.Length);
        }
    }

    private string FullKey(string key) => $"{_options.KeyPrefix}{key}";
}
