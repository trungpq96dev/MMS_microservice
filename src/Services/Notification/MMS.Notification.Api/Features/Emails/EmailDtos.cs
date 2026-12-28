namespace MMS.Notification.Features.Emails;

/// <summary>
/// Một dòng hàng đợi email. Không kèm nội dung HTML: danh sách 50 dòng mà kéo
/// theo 50 thân email thì nặng vô ích, muốn xem thì mở chi tiết.
/// </summary>
public sealed record EmailNotificationDto(
    int Id,
    string EventType,
    string EventLabel,
    string EntityType,
    int? EntityId,
    string? ReferenceNo,
    string ToAddresses,
    string Subject,
    string Status,
    int AttemptCount,
    int MaxAttempts,
    DateTime? NextAttemptAt,
    string? LastError,
    DateTime? SentAt,
    DateTime CreatedAt);

public sealed record EmailNotificationDetailDto(
    EmailNotificationDto Summary,
    string BodyHtml);

public sealed record EmailStatusCountDto(string Status, int Count);
