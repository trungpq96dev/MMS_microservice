namespace MMS.Procurement.Common;

/// <summary>
/// Policy Procurement dùng, và quyền trong DB mở được từng policy: có một quyền trong
/// danh sách là đủ. Admin đổi quyền của role trên màn Roles, không sửa code.
/// </summary>
public static class Policies
{
    public const string InboundRequestCreate   = "InboundRequest.Create";
    public const string RequestRead            = "Request.Read";
    /// <summary>Xem đơn mua và lịch sử nhận hàng.</summary>
    public const string PurchaseOrderRead      = "PurchaseOrder.Read";
    /// <summary>Tạo, sửa, trình và gửi đơn mua cho nhà cung cấp.</summary>
    public const string PurchaseOrderWrite     = "PurchaseOrder.Write";
    /// <summary>Tạo và sửa yêu cầu đặt hàng (PR).</summary>
    public const string PurchaseRequestCreate  = "PurchaseRequest.Create";
    /// <summary>Duyệt yêu cầu đặt hàng (PR) và chuyển thành PO / quản trị kế hoạch PO Month.</summary>
    public const string PurchaseRequestApprove = "PurchaseRequest.Approve";

    public static readonly PolicyPermissionMap Permissions = new(
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            [InboundRequestCreate]   = ["InboundRequests.Create"],
            [RequestRead]            = ["IssueRequests.View", "InboundRequests.View"],
            [PurchaseOrderRead]      = ["PurchaseOrders.View", "PurchaseRequests.View", "PoMonth.View", "GoodsReceipts.View"],
            [PurchaseOrderWrite]     = ["PurchaseOrders.Create"],
            [PurchaseRequestCreate]  = ["PurchaseRequests.Create", "PoMonth.Create"],
            [PurchaseRequestApprove] = ["PurchaseRequests.Approve", "PoMonth.Approve"],
        });
}
