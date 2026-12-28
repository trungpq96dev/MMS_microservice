namespace MMS.Notification.Features.Emails;

/// <summary>
/// Nói chuyện với máy chủ SMTP. Tách khỏi service nghiệp vụ để test chạy được
/// mà không cần SMTP thật.
/// </summary>
public interface IEmailSender
{
    /// <summary>Tắt cấu hình mail thì job nền không chạy và không ai phải chờ timeout.</summary>
    bool IsEnabled { get; }

    Task SendAsync(EmailNotification notification, CancellationToken cancellationToken = default);
}
