namespace MMS.Contracts;

/* Mỗi service trả phần của mình ở /internal/dashboard (Gateway không mở đường
   dẫn này); Reporting ghép lại. */

public sealed record DashboardLowStockDto(
    int MaterialId, string MaterialCode, string MaterialName, string UomCode, string WarehouseCode,
    decimal OnHandQuantity, decimal MinStockLevel, decimal ShortfallQuantity);

public sealed record DashboardBudgetDto(
    int DepartmentId, string DepartmentCode, string DepartmentName, string PeriodCode,
    DateTime PeriodStartDate, DateTime PeriodEndDate,
    decimal AllocatedAmount, decimal ReservedAmount, decimal UsedAmount, decimal AvailableAmount, decimal ConsumedPercent);

public sealed record DashboardFlowRow(int Year, int Month, decimal ReceivedQuantity, decimal IssuedQuantity);

public sealed record DashboardPickingRow(
    int EntityId, string Number, string Title, DateTime ExpiresAt, string ActorName, DateTime At);

public sealed record DashboardApprovalRow(
    int EntityId, string Number, string Title, string Status, string ActorName, DateTime At);

public sealed record WarehouseDashboardSlice(
    int ActiveMaterials, int StockedMaterialCount, decimal InventoryQuantity, decimal InventoryValue,
    int ActivePickingCount, int LowStockCount, decimal NetQtyDelta, decimal NetValueDelta,
    int UnresolvedSapDiffsCount, int RejectedSapBatchesCount, DateTime? LatestSapIssueAt,
    IReadOnlyList<DashboardLowStockDto> LowStock, IReadOnlyList<DashboardFlowRow> MonthlyFlow,
    IReadOnlyList<DashboardPickingRow> ActivePicking);

public sealed record RequisitionDashboardSlice(
    int PendingApprovalsCount, int NewPendingInWindow,
    IReadOnlyList<DashboardBudgetDto> Budgets, IReadOnlyList<DashboardApprovalRow> PendingApprovals);

public sealed record NotificationDashboardSlice(int FailedEmailsCount, DateTime? LatestEmailIssueAt);
