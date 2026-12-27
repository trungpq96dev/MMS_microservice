namespace MMS.Contracts;

/// <summary>
/// Ai nghe event nào. Bên gửi cũng khai báo toàn bộ sơ đồ này khi kết nối, nên
/// event phát ra trước khi bên nhận khởi động lần đầu vẫn nằm chờ trong queue.
/// </summary>
public static class EventTopology
{
    public const string IdentityQueue   = "mms.identity";
    public const string MasterDataQueue = "mms.masterdata";
    public const string RequisitionQueue = "mms.requisition";
    public const string WarehouseQueue   = "mms.warehouse";
    public const string ProcurementQueue = "mms.procurement";
    public const string NotificationQueue = "mms.notification";
    public const string ReportingQueue    = "mms.reporting";

    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> Subscriptions =
        new Dictionary<string, IReadOnlyList<string>>
        {
            [IdentityQueue]   = [DepartmentChanged.RoutingKey],
            [MasterDataQueue] = [UserChanged.RoutingKey, RolePermissionsChanged.RoutingKey],
            [RequisitionQueue] =
            [
                UserChanged.RoutingKey, RolePermissionsChanged.RoutingKey, DepartmentChanged.RoutingKey,
                MaterialChanged.RoutingKey, UnitOfMeasureChanged.RoutingKey, WarehouseChanged.RoutingKey,
                PickingProgressChanged.RoutingKey, GoodsIssued.RoutingKey, IssueCancelDecided.RoutingKey,
                BudgetTopUpApproved.RoutingKey
            ],
            [WarehouseQueue] =
            [
                UserChanged.RoutingKey, RolePermissionsChanged.RoutingKey, DepartmentChanged.RoutingKey,
                MaterialChanged.RoutingKey, UnitOfMeasureChanged.RoutingKey, WarehouseChanged.RoutingKey,
                WarehouseBinChanged.RoutingKey, ShortageReasonChanged.RoutingKey,
                IssueRequestApproved.RoutingKey, IssueCancelRequested.RoutingKey,
                SupplierChanged.RoutingKey, MaterialCategoryChanged.RoutingKey,
                PurchaseOrderSent.RoutingKey, InboundRequestSent.RoutingKey, ReceivingCancelRequested.RoutingKey,
                BudgetTopUpPosted.RoutingKey
            ],
            [ProcurementQueue] =
            [
                UserChanged.RoutingKey, RolePermissionsChanged.RoutingKey, DepartmentChanged.RoutingKey,
                MaterialChanged.RoutingKey, UnitOfMeasureChanged.RoutingKey, WarehouseChanged.RoutingKey,
                WarehouseBinChanged.RoutingKey, ShortageReasonChanged.RoutingKey,
                SupplierChanged.RoutingKey, MaterialCategoryChanged.RoutingKey,
                PurchaseOrderReceived.RoutingKey, InboundRequestReceived.RoutingKey, ReceivingCancelDecided.RoutingKey
            ],
            [NotificationQueue] =
            [
                UserChanged.RoutingKey, RolePermissionsChanged.RoutingKey, DepartmentChanged.RoutingKey,
                MaterialChanged.RoutingKey, UnitOfMeasureChanged.RoutingKey, WarehouseChanged.RoutingKey,
                WarehouseBinChanged.RoutingKey, SupplierChanged.RoutingKey,
                IssueRequestNotice.RoutingKey, BudgetTopUpRequested.RoutingKey, SupplierEmailRequested.RoutingKey,
                PurchaseOrderSent.RoutingKey, InboundRequestSent.RoutingKey, LowStockDetected.RoutingKey
            ],
            [ReportingQueue] = [AuditRecorded.RoutingKey, UserChanged.RoutingKey, RolePermissionsChanged.RoutingKey],
        };
}
