namespace MMS.Notification;

/// <summary>
/// Các sự kiện sinh email ở bảng spec 14. Phase 2 phủ sáu sự kiện đầu — toàn
/// bộ phần thuộc vòng đời yêu cầu xuất. Các sự kiện còn lại thuộc nhập kho,
/// chuyển kho và hoàn tất xuất, sẽ nối vào ở các phase sau.
/// </summary>
public static class EmailEventTypes
{
    public const string RequestCreated  = "RequestCreated";
    public const string RequestSubmitted = "RequestSubmitted";
    public const string LeaderApproved  = "LeaderApproved";
    public const string LeaderRejected  = "LeaderRejected";
    public const string GpsApproved     = "GpsApproved";
    public const string GpsRejected     = "GpsRejected";

    // --- Phase 5: chuyển kho ---
    public const string TransferDispatched = "TransferDispatched";
    public const string TransferCompleted  = "TransferCompleted";

    // --- Phase R3: cảnh báo tồn kho thấp (RabbitMQ consumer) ---
    public const string LowStockAlert      = "LowStockAlert";

    // --- Mua hàng: gửi đơn đặt hàng + QR cho nhà cung cấp ---
    public const string PurchaseOrderSent  = "PurchaseOrderSent";

    // --- Nhập kho không qua PO: gửi phiếu nhập + QR cho nhà cung cấp ---
    public const string InboundRequestSent = "InboundRequestSent";

    public const string BudgetTopUp = "BudgetTopUp";

    public static readonly IReadOnlyList<string> All =
    [
        RequestCreated, RequestSubmitted,
        LeaderApproved, LeaderRejected,
        GpsApproved, GpsRejected,
        TransferDispatched, TransferCompleted,
        LowStockAlert,
        PurchaseOrderSent,
        InboundRequestSent,
        BudgetTopUp,
    ];

    /// <summary>Nhãn tiếng Việt dùng trong tiêu đề email và màn hình theo dõi.</summary>
    public static string Label(string eventType) => eventType switch
    {
        RequestCreated     => "Issue Request Created",
        RequestSubmitted   => "Issue Request Submitted for Approval",
        LeaderApproved     => "Leader Approved",
        LeaderRejected     => "Leader Rejected",
        GpsApproved        => "GPS Approved",
        GpsRejected        => "GPS Rejected",
        TransferDispatched => "Transfer Dispatched from Source Warehouse",
        TransferCompleted  => "Transfer Fully Received at Destination",
        LowStockAlert      => "Low Stock Alert",
        PurchaseOrderSent  => "Purchase Order Sent to Supplier",
        InboundRequestSent => "Inbound Request Sent to Supplier",
        BudgetTopUp        => "Budget Top-Up Requested",
        _                  => eventType,
    };
}
