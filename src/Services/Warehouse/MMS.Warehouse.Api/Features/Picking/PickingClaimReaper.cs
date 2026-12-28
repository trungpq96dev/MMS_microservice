using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MMS.Warehouse.Features.Picking;

/// <summary>
/// Thu hồi các phiên lấy hàng quá hạn (OQ-06 lớp 1).
/// Dùng IDistributedLock (Redis) để chỉ 1 instance API chạy mỗi nhịp khi scale ngang (QĐ-39).
/// </summary>
public sealed class PickingClaimReaper : BackgroundService
{
    private readonly IServiceScopeFactory        _scopeFactory;
    private readonly IDistributedLock            _distributedLock;
    private readonly PickingOptions              _options;
    private readonly ILogger<PickingClaimReaper> _logger;

    public PickingClaimReaper(
        IServiceScopeFactory scopeFactory,
        IDistributedLock distributedLock,
        IOptions<PickingOptions> options,
        ILogger<PickingClaimReaper> logger)
    {
        _scopeFactory    = scopeFactory;
        _distributedLock = distributedLock;
        _options         = options.Value;
        _logger          = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.ReaperEnabled)
        {
            _logger.LogInformation("Job thu hồi phiên lấy hàng đang tắt.");
            return;
        }

        _logger.LogInformation(
            "Job thu hồi phiên lấy hàng chạy mỗi {Interval}s, tối đa {Batch} phiên mỗi nhịp.",
            _options.ReaperIntervalSeconds, _options.ReaperBatchSize);

        using var timer = new PeriodicTimer(
            TimeSpan.FromSeconds(Math.Max(5, _options.ReaperIntervalSeconds)));

        while (await SafeWaitAsync(timer, stoppingToken))
        {
            try
            {
                var lockTtl = TimeSpan.FromSeconds(Math.Max(15, _options.ReaperIntervalSeconds - 5));
                await using var lease = await _distributedLock.TryAcquireAsync(
                    "picking-reaper", lockTtl, stoppingToken);

                if (lease is null)
                {
                    continue;
                }

                await using var scope = _scopeFactory.CreateAsyncScope();

                await scope.ServiceProvider
                    .GetRequiredService<PickingSessionService>()
                    .ReapExpiredSessionsAsync(_options.ReaperBatchSize, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Một nhịp hỏng không được giết job; nhịp sau thử lại.
                _logger.LogError(ex, "Nhịp thu hồi phiên lấy hàng thất bại.");
            }
        }
    }

    private static async Task<bool> SafeWaitAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try
        {
            return await timer.WaitForNextTickAsync(ct);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
