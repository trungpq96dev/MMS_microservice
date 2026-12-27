using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace MMS.BuildingBlocks;

/// <summary>
/// Distributed lock trên Redis (SET key token NX PX ttl + Lua release an toàn)
/// để tránh chạy trùng background worker khi scale nhiều instance API (QĐ-39).
/// Khóa tự gia hạn khi còn được giữ, nên đặt ttl ngắn: tiến trình chết thì nơi khác nhận việc sau tối đa một ttl.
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

    private const string RenewScript = """
        if redis.call('GET', KEYS[1]) == ARGV[1] then
            return redis.call('PEXPIRE', KEYS[1], ARGV[2])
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
            return acquired ? new RedisLockHandle(db, fullKey, token, ttl, _logger) : null;
        }
        catch (Exception ex)
        {
            // Hết giờ ở phía này không có nghĩa là Redis chưa đặt khóa: vẫn phải nhả bằng token của mình,
            // nếu không khóa kẹt lại và mọi nhịp sau im lặng bỏ qua.
            _logger.LogWarning(ex, "Lấy Redis distributed lock lỗi cho {Key}.", fullKey);
            return new RedisLockHandle(db, fullKey, token, ttl, _logger);
        }
    }

    private sealed class RedisLockHandle : IAsyncDisposable
    {
        private readonly IDatabase _db;
        private readonly string _key;
        private readonly string _token;
        private readonly ILogger _logger;
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _renewal;
        private int _disposed;

        public RedisLockHandle(IDatabase db, string key, string token, TimeSpan ttl, ILogger logger)
        {
            _db     = db;
            _key    = key;
            _token  = token;
            _logger = logger;
            _renewal = RenewAsync(ttl);
        }

        private async Task RenewAsync(TimeSpan ttl)
        {
            using var timer = new PeriodicTimer(ttl / 3);
            try
            {
                while (await timer.WaitForNextTickAsync(_stop.Token))
                {
                    try
                    {
                        await _db.ScriptEvaluateAsync(
                            RenewScript, [(RedisKey)_key], [(RedisValue)_token, (long)ttl.TotalMilliseconds]);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Gia hạn Redis lock lỗi cho {Key}; sẽ thử lại.", _key);
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            await _stop.CancelAsync();
            await _renewal;
            _stop.Dispose();

            try
            {
                await _db.ScriptEvaluateAsync(ReleaseScript, [(RedisKey)_key], [(RedisValue)_token]);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Nhả Redis lock lỗi cho {Key}; khóa tự hết hạn.", _key);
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
