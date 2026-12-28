namespace MMS.Notification.Features.Emails;

/// <summary>
/// Cấu hình gửi mail. Mật khẩu SMTP không nằm trong repository: để trống ở
/// appsettings và đặt qua biến môi trường MMS_Mail__Password khi cần
/// (spec 23). Demo chạy với smtp4dev trên máy local nên không cần mật khẩu.
/// </summary>
public sealed class MailOptions
{
    public const string SectionName = "Mail";

    /// <summary>Tắt thì nghiệp vụ vẫn xếp hàng email, chỉ job nền không gửi.</summary>
    public bool Enabled { get; set; }

    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 2525;
    public bool UseStartTls { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;

    public string FromAddress { get; set; } = "mms-demo@mms.local";
    public string FromName { get; set; } = "MMS GPS Demo";

    /// <summary>Gốc URL của Frontend, để dựng link đến màn hình chi tiết (spec 14).</summary>
    public string AppBaseUrl { get; set; } = "http://localhost:4200";

    /// <summary>Số lần thử trước khi bỏ cuộc và chuyển sang Dead.</summary>
    public int MaxAttempts { get; set; } = 5;

    /// <summary>Nhịp quét hàng đợi của job nền.</summary>
    public int PumpIntervalSeconds { get; set; } = 10;

    /// <summary>Số email lấy ra mỗi nhịp.</summary>
    public int BatchSize { get; set; } = 20;

    /// <summary>Thời gian chờ trước lần thử lại đầu tiên; các lần sau nhân đôi.</summary>
    public int RetryBaseSeconds { get; set; } = 30;

    public int TimeoutSeconds { get; set; } = 15;
}
