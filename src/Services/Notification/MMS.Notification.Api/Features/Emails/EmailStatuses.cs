namespace MMS.Notification.Features.Emails;

/// <summary>Trạng thái một email trong hàng đợi (spec 14).</summary>
public static class EmailStatuses
{
    /// <summary>Đã xếp hàng, chưa gửi lần nào.</summary>
    public const string Pending = "Pending";

    /// <summary>Đã gửi thành công.</summary>
    public const string Sent = "Sent";

    /// <summary>Gửi hỏng nhưng còn lượt thử; job nền sẽ quay lại.</summary>
    public const string Failed = "Failed";

    /// <summary>Hết lượt thử. Không tự gửi lại nữa, phải có người bấm.</summary>
    public const string Dead = "Dead";

    public static readonly IReadOnlyList<string> All = [Pending, Sent, Failed, Dead];

    /// <summary>Job nền chỉ nhặt những dòng này.</summary>
    public static bool IsSendable(string status) => status is Pending or Failed;
}
