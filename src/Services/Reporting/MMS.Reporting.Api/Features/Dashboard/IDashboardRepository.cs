namespace MMS.Reporting.Features.Dashboard;

/// <summary>Ảnh chụp toàn bộ màn hình tổng quan trong một Stored Procedure duy nhất.</summary>
public sealed record DashboardSnapshot(
    int ActiveMaterials,
    int StockedMaterialCount,
    decimal InventoryQuantity,
    decimal InventoryValue,
    int PendingApprovalsCount,
    int NewPendingInWindow,
    int ActivePickingCount,
    int LowStockCount,
    decimal NetQtyDelta,
    decimal NetValueDelta,
    int UnresolvedSapDiffsCount,
    int RejectedSapBatchesCount,
    DateTime? LatestSapIssueAt,
    int FailedEmailsCount,
    DateTime? LatestEmailIssueAt,
    IReadOnlyList<DashboardBudgetDto> Budgets,
    IReadOnlyList<DashboardLowStockDto> LowStock,
    IReadOnlyList<DashboardMonthlyFlowDto> MonthlyFlow,
    IReadOnlyList<DashboardTaskDto> PendingApprovals,
    IReadOnlyList<DashboardTaskDto> ActivePicking,
    IReadOnlyList<DashboardActivityDto> RecentActivities,
    IReadOnlyList<string> UnavailableServices);

/// <summary>Số liệu cho màn hình tổng quan.</summary>
public interface IDashboardRepository
{
    /// <summary>Đọc toàn bộ tập kết quả của màn hình tổng quan trong 1 round-trip SP.</summary>
    Task<DashboardSnapshot> GetSnapshotAsync(
        DateTime fromUtc, int listSize, int days = 7, CancellationToken ct = default);
}
