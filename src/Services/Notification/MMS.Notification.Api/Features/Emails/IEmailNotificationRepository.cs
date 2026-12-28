namespace MMS.Notification.Features.Emails;

public interface IEmailNotificationRepository
{
    /// <summary>Giữ chứng từ để dựng tem QR lúc gửi. Bỏ qua khi email bị lọc trùng (Id = 0).</summary>
    Task SaveDocumentAsync(int emailId, SupplierDocument document, CancellationToken ct = default);

    Task<SupplierDocument?> GetDocumentAsync(int emailId, CancellationToken ct = default);

    Task<int> InsertAsync(EmailNotification notification, CancellationToken cancellationToken = default);

    Task<EmailNotification?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    Task<PagedResult<EmailNotification>> SearchAsync(
        PagedQuery query, EmailNotificationFilter filter, CancellationToken cancellationToken = default);

    /// <summary>
    /// Các email đến hạn gửi, cũ trước. Job nền gọi hàm này mỗi nhịp.
    /// </summary>
    Task<IReadOnlyList<EmailNotification>> GetDueAsync(
        DateTime nowUtc, int take, CancellationToken cancellationToken = default);

    Task MarkSentAsync(int id, DateTime sentAtUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ghi nhận một lần gửi hỏng: tăng số lần thử, hẹn giờ thử lại, và chuyển
    /// sang Dead khi hết lượt.
    /// </summary>
    Task MarkFailedAsync(
        int id, string error, DateTime? nextAttemptUtc, bool dead,
        CancellationToken cancellationToken = default);

    /// <summary>Đưa một email Dead hoặc Failed trở lại hàng đợi.</summary>
    Task<bool> RequeueAsync(int id, DateTime nowUtc, CancellationToken cancellationToken = default);

    /// <summary>Đếm theo trạng thái, cho ô tổng quan ở màn hình theo dõi.</summary>
    Task<IReadOnlyList<EmailStatusCount>> CountByStatusAsync(CancellationToken cancellationToken = default);
}

public sealed class EmailNotificationFilter
{
    public string? Status { get; set; }
    public string? EventType { get; set; }
    public string? EntityType { get; set; }
    public int? EntityId { get; set; }
}

public sealed class EmailStatusCount
{
    public string Status { get; set; } = string.Empty;
    public int Count { get; set; }
}
