using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MMS.Notification.Features.Emails;

/// <summary>
/// Một nhịp của hàng đợi email: lấy các dòng đến hạn và gửi từng cái.
///
/// Tách khỏi <see cref="EmailQueueWorker"/> để test gọi được một nhịp và xem
/// kết quả, thay vì phải chờ đồng hồ của job nền. Logic retry nằm ở đây, mà
/// retry là phần spec 14 yêu cầu rõ nên nó cần có test thật.
/// </summary>
public sealed class EmailQueuePump
{
    private readonly IEmailNotificationRepository _emails;
    private readonly IEmailSender                 _sender;
    private readonly IDateTimeProvider            _clock;
    private readonly MailOptions                  _options;
    private readonly ILogger<EmailQueuePump>      _logger;

    public EmailQueuePump(
        IEmailNotificationRepository emails,
        IEmailSender sender,
        IDateTimeProvider clock,
        IOptions<MailOptions> options,
        ILogger<EmailQueuePump> logger)
    {
        _emails  = emails;
        _sender  = sender;
        _clock   = clock;
        _options = options.Value;
        _logger  = logger;
    }

    /// <summary>
    /// Gửi các email đến hạn. Mỗi email tự chịu kết quả của mình — một cái
    /// hỏng không chặn những cái còn lại trong cùng nhịp.
    /// </summary>
    /// <returns>Số email đã gửi thành công.</returns>
    public async Task<int> PumpOnceAsync(CancellationToken ct = default)
    {
        var due  = await _emails.GetDueAsync(_clock.UtcNow, Math.Max(1, _options.BatchSize), ct);
        var sent = 0;

        foreach (var email in due)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                await _sender.SendAsync(email, ct);
                await _emails.MarkSentAsync(email.Id, _clock.UtcNow, ct);
                sent++;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                // Đang tắt máy chủ: để nguyên trạng thái, nhịp sau gửi lại.
                throw;
            }
            catch (Exception ex)
            {
                var attempts = email.AttemptCount + 1;
                var dead     = attempts >= email.MaxAttempts;

                await _emails.MarkFailedAsync(
                    email.Id,
                    ex.Message,
                    dead ? null : _clock.UtcNow.AddSeconds(BackoffSeconds(attempts)),
                    dead,
                    ct);

                _logger.Log(
                    dead ? LogLevel.Error : LogLevel.Warning, ex,
                    "Gửi email {EmailId} thất bại lần {Attempt}/{MaxAttempts}{Suffix}.",
                    email.Id, attempts, email.MaxAttempts,
                    dead ? " — bỏ cuộc, chuyển sang Dead" : string.Empty);
            }
        }

        return sent;
    }

    /// <summary>Backoff nhân đôi: 30s, 60s, 120s... chặn trần ở 1 giờ.</summary>
    private int BackoffSeconds(int attempt)
    {
        var baseSeconds = Math.Max(1, _options.RetryBaseSeconds);
        var delay       = baseSeconds * Math.Pow(2, Math.Min(attempt - 1, 10));

        return (int)Math.Min(delay, TimeSpan.FromHours(1).TotalSeconds);
    }
}
