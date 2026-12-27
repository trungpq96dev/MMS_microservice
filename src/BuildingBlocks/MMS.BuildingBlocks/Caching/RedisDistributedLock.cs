using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace MMS.BuildingBlocks;

/// <summary>
/// Distributed lock trên Redis (SET key token NX PX ttl + Lua release an toàn)
/// để tránh chạy trùng background worker khi scale nhiều instance API (QĐ-39).
/// </summary>
public sealed class RedisDistributedLock : IDistributedLock
{
    private const string ReleaseScript = """
        if redis.call('GET', KEYS[1]) == ARGV[1] then
            return redis.call('DEL', KEYS[1])
        else
            return 0
        end
        """;

    private readonly RedisConnectionProvider _provider;
    private readonly RedisOptions _options;
    private readonly ILogger<RedisDistributedLock> _logger;

    public RedisDistributedLock(
        RedisConnectionProvider provider,
        IOptions<RedisOptions> options,
        ILogger<RedisDistributedLock> logger)
    {
        _provider = provider;
        _options  = options.Value;
        _logger   = logger;
    }

    public async Task<IAsyncDisposable?> TryAcquireAsync(
        string lockKey, TimeSpan ttl, CancellationToken ct = default)
    {
        var db = await _provider.GetDatabaseAsync(ct);
        if (db is null)
        {
            // Không nối được Redis -> cho phép chạy (single-instance fallback).
            return NoOpHandle.Instance;
        }

        var fullKey = $"{_options.KeyPrefix}lock:{lockKey}";
        var token   = Guid.NewGuid().ToString("N");

        try
        {
            var acquired = await db.StringSetAsync(fullKey, token, ttl, When.NotExists);
            return acquired ? new RedisLockHandle(db, fullKey, token, _logger) : null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Lấy Redis distributed lock lỗi cho {Key}.", fullKey);
            return NoOpHandle.Instance;
        }
    }

    private sealed class RedisLockHandle : IAsyncDisposable
    {
        private readonly IDatabase _db;
        private readonly string _key;
        private readonly string _token;
        private readonly ILogger _logger;
        private int _disposed;

        public RedisLockHandle(IDatabase db, string key, string token, ILogger logger)
        {
            _db     = db;
            _key    = key;
            _token  = token;
            _logger = logger;
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            try
            {
                await _db.ScriptEvaluateAsync(ReleaseScript, [(RedisKey)_key], [(RedisValue)_token]);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Nhả Redis lock lỗi cho {Key}.", _key);
            }
        }
    }

    private sealed class NoOpHandle : IAsyncDisposable
    {
        public static readonly NoOpHandle Instance = new();
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

/// <summary>Fallback lock khi Redis:Enabled = false (chạy 1 tiến trình).</summary>
public sealed class NoOpDistributedLock : IDistributedLock
{
    private sealed class Handle : IAsyncDisposable
    {
        public static readonly Handle Instance = new();
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    public Task<IAsyncDisposable?> TryAcquireAsync(
        string lockKey, TimeSpan ttl, CancellationToken ct = default) =>
        Task.FromResult<IAsyncDisposable?>(Handle.Instance);
}
