using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace MMS.BuildingBlocks;

/// <summary>
/// Thu hồi JWT tức thì trên Redis (key = mms:jwt:revoked:{jti}, TTL = thời gian sống còn lại).
/// Kèm bộ nhớ dự phòng tại tiến trình nếu Redis tạm mất kết nối.
/// </summary>
public sealed class RedisTokenBlacklistService : ITokenBlacklistService
{
    private readonly RedisConnectionProvider _provider;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<RedisTokenBlacklistService> _logger;
    private readonly ConcurrentDictionary<string, DateTime> _localFallback = new(StringComparer.Ordinal);

    public RedisTokenBlacklistService(
        RedisConnectionProvider provider,
        IDateTimeProvider clock,
        ILogger<RedisTokenBlacklistService> logger)
    {
        _provider = provider;
        _clock    = clock;
        _logger   = logger;
    }

    public async Task RevokeAsync(string jti, TimeSpan remainingTtl, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(jti) || remainingTtl <= TimeSpan.Zero)
        {
            return;
        }

        _localFallback[jti] = _clock.UtcNow.Add(remainingTtl);

        var db = await _provider.GetDatabaseAsync(ct);
        if (db is null)
        {
            return;
        }

        try
        {
            await db.StringSetAsync(FullKey(jti), "1", remainingTtl);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Ghi JWT blacklist vào Redis lỗi cho jti {Jti}.", jti);
        }
    }

    public async Task<bool> IsRevokedAsync(string jti, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(jti))
        {
            return false;
        }

        var now = _clock.UtcNow;
        if (_localFallback.TryGetValue(jti, out var exp))
        {
            if (exp > now)
            {
                return true;
            }
            _localFallback.TryRemove(jti, out _);
        }

        var db = await _provider.GetDatabaseAsync(ct);
        if (db is null)
        {
            return false;
        }

        try
        {
            return await db.KeyExistsAsync(FullKey(jti));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Kiểm tra JWT blacklist trên Redis lỗi cho jti {Jti}.", jti);
            return false;
        }
    }

    /// <summary>Chung cho mọi service, khác với KeyPrefix của cache.</summary>
    private static string FullKey(string jti) => $"mmsms:jwt:revoked:{jti}";
}

/// <summary>Fallback JWT blacklist trong bộ nhớ khi Redis:Enabled = false.</summary>
public sealed class InMemoryTokenBlacklistService : ITokenBlacklistService
{
    private readonly ConcurrentDictionary<string, DateTime> _revoked = new(StringComparer.Ordinal);
    private readonly IDateTimeProvider _clock;

    public InMemoryTokenBlacklistService(IDateTimeProvider clock) => _clock = clock;

    public Task RevokeAsync(string jti, TimeSpan remainingTtl, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(jti) && remainingTtl > TimeSpan.Zero)
        {
            _revoked[jti] = _clock.UtcNow.Add(remainingTtl);
        }

        return Task.CompletedTask;
    }

    public Task<bool> IsRevokedAsync(string jti, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(jti))
        {
            return Task.FromResult(false);
        }

        if (_revoked.TryGetValue(jti, out var exp))
        {
            if (exp > _clock.UtcNow)
            {
                return Task.FromResult(true);
            }
            _revoked.TryRemove(jti, out _);
        }

        return Task.FromResult(false);
    }
}
