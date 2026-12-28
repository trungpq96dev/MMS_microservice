namespace MMS.Requisition.Features.IssueRequests;

/// <summary>
/// Trạng thái phê duyệt của Issue Request (spec 5.3).
/// "GPSPending" của spec chính là <see cref="LeaderApproved"/>: đã qua Leader,
/// đang chờ GPS. Không tách thêm trạng thái cho cùng một tình trạng.
/// </summary>
public static class ApprovalStatuses
{
    public const string Draft          = "Draft";
    public const string Submitted      = "Submitted";
    public const string LeaderApproved = "LeaderApproved";
    public const string LeaderRejected = "LeaderRejected";
    public const string GpsApproved    = "GPSApproved";
    public const string GpsRejected    = "GPSRejected";
    public const string Cancelled      = "Cancelled";

    /// <summary>
    /// Đã GPS duyệt, đang chờ kho xác nhận chưa ai lấy hàng. Kho đồng ý thì sang
    /// Cancelled và hoàn ngân sách; kho từ chối thì về lại GPSApproved.
    /// </summary>
    public const string CancelRequested = "CancelRequested";

    /// <summary>Các trạng thái mà request còn sửa/xóa được.</summary>
    public static bool IsEditable(string status) => status == Draft;

    /// <summary>OQ-02: còn hủy được khi chưa qua GPS.</summary>
    public static bool IsCancellable(string status) =>
        status is Submitted or LeaderApproved;

    /// <summary>Đã kết thúc, không còn chuyển trạng thái phê duyệt nữa.</summary>
    public static bool IsClosed(string status) =>
        status is LeaderRejected or GpsRejected or Cancelled;

    /// <summary>
    /// Nhãn tiếng Việt cho email. Frontend có bảng nhãn riêng vì nó còn cần
    /// thêm màu; chỗ này chỉ cần chữ.
    /// </summary>
    public static string Label(string status) => status switch
    {
        Draft          => "Draft",
        Submitted      => "Pending Leader Approval",
        LeaderApproved => "Pending GPS Approval",
        LeaderRejected => "Rejected by Leader",
        GpsApproved    => "Approved, Ready for Picking",
        GpsRejected    => "Rejected by GPS",
        Cancelled      => "Cancelled",
        CancelRequested => "Cancelling, Waiting for Warehouse",
        _              => status,
    };
}

/// <summary>Trạng thái lấy hàng, tách khỏi phê duyệt theo gợi ý ở spec 5.3.</summary>
public static class FulfillmentStatuses
{
    public const string NotStarted      = "NotStarted";
    public const string Picking         = "Picking";
    public const string PartiallyIssued = "PartiallyIssued";
    public const string Completed       = "Completed";
}

/// <summary>Cấp phê duyệt (dbo.IssueApprovals.ApprovalLevel).</summary>
public static class ApprovalLevels
{
    public const string Leader = "Leader";
    public const string Gps    = "GPS";
}

/// <summary>Quyết định phê duyệt (dbo.IssueApprovals.Decision).</summary>
public static class ApprovalDecisions
{
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
}
