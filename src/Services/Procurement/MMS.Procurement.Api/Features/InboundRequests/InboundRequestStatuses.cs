namespace MMS.Procurement.Features.InboundRequests;

/// <summary>
/// Trạng thái riêng của phiếu nhập. Từ lúc gửi nhà cung cấp trở đi phiếu dùng
/// chung trạng thái với đơn mua, xem <see cref="PurchaseOrderStatuses"/>.
/// </summary>
public static class InboundRequestStatuses
{
    public const string Draft     = "Draft";
    public const string Submitted = "Submitted";
    public const string Cancelled = "Cancelled";

    public static string Label(string status) => status switch
    {
        Submitted => "Pending Leader Approval",
        PurchaseOrderStatuses.CancelRequested => PurchaseOrderStatuses.Label(status),
        _ => status,
    };
}
