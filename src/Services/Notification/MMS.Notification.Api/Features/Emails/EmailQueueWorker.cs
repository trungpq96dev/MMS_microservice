using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MMS.Notification.Features.Emails;

/// <summary>
/// Job nền chạy <see cref="EmailQueuePump"/> theo nhịp (spec 14: "nên có
/// retry/log lỗi gửi email").
///
/// Nghiệp vụ chỉ ghi dòng Pending rồi trả lời người dùng ngay. Job này mới là
/// nơi chờ SMTP, nên SMTP chậm hay chết cũng không làm chậm một lần duyệt.
/// </summary>
public sealed class EmailQueueWorker : BackgroundService
{
    private readonly IServiceScopeFactory        _scopeFactory;
    private readonly MailOptions                 _options;
    private readonly IDistributedLock            _lock;
    private readonly ILogger<EmailQueueWorker>   _logger;

    public EmailQueueWorker(
        IServiceScopeFactory scopeFactory,
        IOptions<MailOptions> options,
        IDistributedLock distributedLock,
        ILogger<EmailQueueWorker> logger)
    {
        _scopeFactory  = scopeFactory;
        _options       = options.Value;
        _lock = distributedLock;
        _logger        = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation("Mail đang tắt (Mail:Enabled = false); job gửi email không chạy.");
            return;
        }

        _logger.LogInformation(
            "Job gửi email chạy mỗi {Interval}s, tối đa {Batch} email mỗi nhịp, gửi tới {Host}:{Port}.",
            _options.PumpIntervalSeconds, _options.BatchSize, _options.Host, _options.Port);

        using var timer = new PeriodicTimer(
            TimeSpan.FromSeconds(Math.Max(1, _options.PumpIntervalSeconds)));

        while (await SafeWaitAsync(timer, stoppingToken))
        {
            try
            {
                // Nhiều instance thì chỉ một nơi gửi, nếu không người nhận có hai thư giống nhau.
                await using var lease = await _lock.TryAcquireAsync("email-pump", TimeSpan.FromSeconds(30), stoppingToken);
                if (lease is null)
                {
                    continue;
                }

                // Scope riêng mỗi nhịp: repository và UnitOfWork đăng ký theo scope.
                await using var scope = _scopeFactory.CreateAsyncScope();

                await scope.ServiceProvider
                    .GetRequiredService<EmailQueuePump>()
                    .PumpOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Một nhịp hỏng không được phép giết job; nhịp sau thử lại.
                _logger.LogError(ex, "Nhịp gửi email thất bại.");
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
