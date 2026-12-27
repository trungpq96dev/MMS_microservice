namespace MMS.Warehousing;

/// <summary>
/// Trạng thái đơn mua hàng (spec 9.1).
///
/// <c>Sent</c> là mốc quan trọng: từ lúc đó QR kiện đã in ra và đưa cho nhà
/// cung cấp, nên dòng hàng của đơn không được sửa nữa.
/// </summary>
public static class PurchaseOrderStatuses
{
    public const string Draft             = "Draft";
    public const string Submitted         = "Submitted";
    public const string Sent              = "Sent";
    public const string PartiallyReceived = "PartiallyReceived";
    public const string Completed         = "Completed";
    public const string Cancelled         = "Cancelled";

    /// <summary>Chỉ đơn chưa gửi nhà cung cấp mới sửa được dòng hàng.</summary>
    public static bool IsEditable(string status) =>
        status is Draft or Submitted;

    /// <summary>Đơn đã gửi và chưa đóng thì nhận hàng được.</summary>
    public static bool IsReceivable(string status) =>
        status is Sent or PartiallyReceived;

    /// <summary>Hủy được khi chưa có hàng nào về.</summary>
    public static bool IsCancellable(string status) =>
        status is Draft or Submitted or Sent;

    public static string Label(string status) => status switch
    {
        Draft             => "Draft",
        Submitted         => "Submitted",
        Sent              => "Sent to Supplier",
        PartiallyReceived => "Partially Received",
        Completed         => "Completed",
        Cancelled         => "Cancelled",
        _                 => status,
    };
}

/// <summary>Loại thao tác khi nhận hàng, giống cách picking phân loại.</summary>
public static class ReceivingScanTypes
{
    /// <summary>Quét một kiện đã sinh QR từ lúc tạo PO.</summary>
    public const string Package = "Package";

    /// <summary>Nhập số lượng lẻ cho vật tư không bắt buộc chia kiện.</summary>
    public const string Loose = "Loose";
}
