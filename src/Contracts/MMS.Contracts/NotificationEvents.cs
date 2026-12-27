namespace MMS.Contracts;

public sealed record IssueNoticeLine(int MaterialId, decimal RequestedQuantity, decimal UnitPrice, decimal TotalAmount);

/// <summary>Người duyệt theo ma trận duyệt tại thời điểm phát; null thì Notification tìm theo vai trò.</summary>
public sealed record IssueNoticeApprovers(
    string? LeaderEmail, string? LeaderFullName, string? BackupLeaderEmail, string? BackupLeaderFullName,
    string? GpsEmail, string? GpsFullName, string? CcEmails);

/// <summary>Requisition phát ở mỗi bước duyệt cần báo cho người liên quan.</summary>
public sealed record IssueRequestNotice(
    string EventType, int Id, string RequestNumber, int RequesterUserId, int DepartmentId, int WarehouseId,
    string Purpose, string ApprovalStatus, decimal TotalAmount, decimal BudgetAmount, string? Comment,
    IssueNoticeApprovers? Approvers, IReadOnlyList<IssueNoticeLine> Lines, EventActor Actor) : IIntegrationEvent
{
    public static string RoutingKey => "requisition.issue-request.notice";
}

public sealed record BudgetTopUpRequested(
    int Id, string YearMonth, string ScopeLabel, decimal Amount, string Reason, string ContactEmail, EventActor Actor)
    : IIntegrationEvent
{
    public static string RoutingKey => "requisition.budget.top-up-requested";
}

/// <summary>Mang lại toàn bộ đơn, để đơn gửi trước khi có Notification vẫn gửi lại thư được.</summary>
public sealed record SupplierEmailRequested(PurchaseOrderSent Order, EventActor Actor) : IIntegrationEvent
{
    public static string RoutingKey => "procurement.supplier-email.requested";
}

/// <summary>Warehouse phát khi xuất kho làm tồn khả dụng xuống dưới mức tối thiểu.</summary>
public sealed record LowStockDetected(int MaterialId, int WarehouseId, decimal AvailableQuantity, decimal MinStockLevel)
    : IIntegrationEvent
{
    public static string RoutingKey => "warehouse.stock.low";
}
