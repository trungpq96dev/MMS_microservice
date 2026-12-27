using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace MMS.BuildingBlocks;

/// <summary>
/// Quản lý kết nối Redis dùng chung (IConnectionMultiplexer là thread-safe và
/// được thiết kế sống suốt vòng đời ứng dụng). AbortOnConnectFail = false để
/// API vẫn khởi động được nếu Redis lên chậm hơn vài giây.
/// </summary>
public sealed class RedisConnectionProvider : IAsyncDisposable
{
    private readonly RedisOptions _options;
    private readonly ILogger<RedisConnectionProvider> _logger;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private ConnectionMultiplexer? _mux;
    private bool _disposed;

    public RedisConnectionProvider(
        IOptions<RedisOptions> options,
        ILogger<RedisConnectionProvider> logger)
    {
        _options = options.Value;
        _logger  = logger;
    }

    public bool IsEnabled => _options.Enabled;

    public async Task<IDatabase?> GetDatabaseAsync(CancellationToken ct = default)
    {
        if (!_options.Enabled || _disposed)
        {
            return null;
        }

        if (_mux is { IsConnected: true })
        {
            return _mux.GetDatabase();
        }

        await _initLock.WaitAsync(ct);
        try
        {
            if (_mux is null)
            {
                var config = ConfigurationOptions.Parse(_options.ConnectionString);
                config.AbortOnConnectFail = false;
                config.ConnectRetry       = 3;
                config.ConnectTimeout     = 3000;
                config.SyncTimeout        = 3000;

                _mux = await ConnectionMultiplexer.ConnectAsync(config);
                _logger.LogInformation("Đã khởi tạo kết nối Redis tới {Endpoints}.", _options.ConnectionString);
            }

            return _mux.IsConnected ? _mux.GetDatabase() : null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không kết nối được Redis tại {Endpoints}.", _options.ConnectionString);
            return null;
        }
        finally
        {
            _initLock.Release();
        }
    }

    public async Task<string> CheckHealthAsync(CancellationToken ct = default)
    {
        if (!_options.Enabled)
        {
            return "disabled";
        }

        try
        {
            var db = await GetDatabaseAsync(ct);
            if (db is null)
            {
                return "unhealthy";
            }

            await db.PingAsync();
            return "ok";
        }
        catch
        {
            return "unhealthy";
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_mux is not null)
        {
            await _mux.CloseAsync();
            _mux.Dispose();
        }
        _initLock.Dispose();
    }
}
