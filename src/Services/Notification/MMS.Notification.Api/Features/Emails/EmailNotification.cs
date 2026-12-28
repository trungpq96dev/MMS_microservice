namespace MMS.Notification.Features.Emails;

/// <summary>
/// Một email đã xếp hàng. Nghiệp vụ ghi dòng này trong cùng transaction với
/// thay đổi nghiệp vụ; job nền mới là nơi thật sự nói chuyện với SMTP.
/// </summary>
public sealed class EmailNotification
{
    public int Id { get; set; }

    public string EventType { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public int? EntityId { get; set; }
    public string? ReferenceNo { get; set; }

    /// <summary>Khóa chống trùng, ví dụ "IssueRequest:12:LeaderApproved".</summary>
    public string? DedupKey { get; set; }

    /// <summary>Danh sách địa chỉ, phân tách bằng ';'.</summary>
    public string ToAddresses { get; set; } = string.Empty;

    public string Subject { get; set; } = string.Empty;
    public string BodyHtml { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;
    public int AttemptCount { get; set; }
    public int MaxAttempts { get; set; }
    public DateTime? NextAttemptAt { get; set; }
    public string? LastError { get; set; }
    public DateTime? SentAt { get; set; }

    public int? CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public byte[]? RowVersion { get; set; }

    public IReadOnlyList<string> Recipients() =>
        ToAddresses.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
