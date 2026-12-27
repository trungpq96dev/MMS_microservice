namespace MMS.Contracts;

/// <summary>Người gây ra thay đổi, để bên nhận ghi sổ và audit đúng tên.</summary>
public sealed record EventActor(int? UserId, string? UserName);

public sealed record ApprovedIssueLine(
    int Id, int LineNumber, int MaterialId, int WarehouseId, decimal RequestedQuantity,
    decimal UnitPrice, decimal TotalAmount, DateOnly? RequiredDate,
    bool BudgetRequired, bool PackingRequired, bool FifoRequired, decimal MasterMaterialSize, string? Note);

/// <summary>Requisition phát khi GPS duyệt. Warehouse chụp lại thành lệnh lấy hàng.</summary>
public sealed record IssueRequestApproved(
    int Id, string RequestNumber, int RequesterUserId, int DepartmentId, int WarehouseId,
    int? AssignedLeaderUserId, int? BackupLeaderUserId, int? AssignedGpsUserId,
    DateTime RequestDate, DateOnly? RequiredDate, string Purpose, string? Notes,
    decimal TotalAmount, decimal BudgetAmount, DateTime ApprovedAt,
    IReadOnlyList<ApprovedIssueLine> Lines) : IIntegrationEvent
{
    public static string RoutingKey => "requisition.issue-request.approved";
}

/// <summary>Requisition xin hủy phiếu đã duyệt; chỉ Warehouse biết đã ai động vào hàng chưa.</summary>
public sealed record IssueCancelRequested(int RequestId, string RequestNumber, string Reason, EventActor Actor)
    : IIntegrationEvent
{
    public static string RoutingKey => "requisition.issue-request.cancel-requested";
}

/// <summary>Warehouse trả lời yêu cầu hủy.</summary>
public sealed record IssueCancelDecided(
    int RequestId, bool Accepted, string Reason, string? RejectedBecause, EventActor Actor) : IIntegrationEvent
{
    public static string RoutingKey => "warehouse.issue-cancel.decided";
}

/// <summary>Warehouse phát khi tiến độ lấy hàng đổi, trừ bước hoàn tất.</summary>
public sealed record PickingProgressChanged(int RequestId, string FulfillmentStatus) : IIntegrationEvent
{
    public static string RoutingKey => "warehouse.picking.progress-changed";
}

public sealed record IssuedLine(int RequestLineId, decimal Quantity);

/// <summary>
/// Warehouse phát khi đã trừ tồn. Requisition tự tính tiền từ đơn giá của phiếu
/// gốc để quyết toán ngân sách, không tin số tiền từ bên ngoài.
/// </summary>
public sealed record GoodsIssued(
    int RequestId, string TransactionNumber, DateTime IssuedAt, bool IsShortClosed, string? ClosingReason,
    IReadOnlyList<IssuedLine> Lines, EventActor Actor) : IIntegrationEvent
{
    public static string RoutingKey => "warehouse.goods.issued";
}
