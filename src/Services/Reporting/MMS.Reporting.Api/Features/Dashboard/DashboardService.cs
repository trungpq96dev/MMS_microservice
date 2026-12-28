using Microsoft.Extensions.Options;

namespace MMS.Reporting.Features.Dashboard;

/// <summary>
/// Màn hình tổng quan (spec 15.1): lấy ảnh chụp toàn bộ KPI, xu hướng, ngân sách,
/// biểu đồ nhập/xuất, việc chờ duyệt, hoạt động gần đây và cảnh báo hệ thống trong 1 SP.
/// </summary>
public sealed class DashboardService
{
    private const int FlowMonths = 6;
    private const int ListSize   = 6;

    private readonly IDashboardRepository _repo;
    private readonly IDateTimeProvider _clock;
    private readonly ICacheService _cache;
    private readonly TimeSpan _cacheTtl;

    public DashboardService(
        IDashboardRepository repo,
        IDateTimeProvider clock,
        ICacheService cache,
        IOptions<RedisOptions> redisOptions)
    {
        _repo     = repo;
        _clock    = clock;
        _cache    = cache;
        _cacheTtl = TimeSpan.FromSeconds(Math.Max(0, redisOptions.Value.DashboardTtlSeconds));
    }

    public Task<DashboardDto> GetAsync(int days = 7, CancellationToken ct = default)
    {
        var safeDays = days is 7 or 30 or 90 ? days : 7;

        if (_cacheTtl <= TimeSpan.Zero || safeDays != 7)
        {
            return LoadFromDbAsync(safeDays, ct);
        }

        return _cache.GetOrCreateAsync(CacheKeys.Dashboard, _cacheTtl, token => LoadFromDbAsync(7, token), ct);
    }

    private async Task<DashboardDto> LoadFromDbAsync(int days, CancellationToken token)
        {
            var now  = _clock.UtcNow;
            var from = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc)
                .AddMonths(-(FlowMonths - 1));

            var snap = await _repo.GetSnapshotAsync(from, ListSize, days, token);

            var qtyTrend   = ComputeTrendPercent(snap.InventoryQuantity, snap.NetQtyDelta);
            var valueTrend = ComputeTrendPercent(snap.InventoryValue, snap.NetValueDelta);

            var stats = new List<DashboardStatDto>
            {
                new("materials", "Active Materials", snap.ActiveMaterials, "number",
                    "Active items in material master",
                    SubValue: $"{snap.StockedMaterialCount} items in stock"),
                new("inventory", "Total Stock", snap.InventoryQuantity, "number",
                    $"Total quantity across warehouses ({snap.StockedMaterialCount} materials)",
                    TrendPercent: qtyTrend,
                    SubValue: $"{snap.StockedMaterialCount} materials"),
                new("inventoryValue", "Inventory Value", snap.InventoryValue, "currency",
                    "Based on weighted average unit cost",
                    TrendPercent: valueTrend),
                new("pendingApprovals", "Pending Approvals", snap.PendingApprovalsCount, "number",
                    "Requests awaiting Leader or GPS sign-off",
                    SubValue: snap.NewPendingInWindow > 0 ? $"+{snap.NewPendingInWindow} new ({days}d)" : null),
                new("activePicking", "Active Picking", snap.ActivePickingCount, "number",
                    "Picking sessions currently held by operators"),
                new("lowStock", "Below Min Stock", snap.LowStockCount, "number",
                    "Materials below minimum stock level",
                    SubValue: snap.LowStockCount > 0 ? "Replenishment needed" : "Healthy stock levels"),
            };

            var flowByKey = snap.MonthlyFlow.ToDictionary(f => (f.Year, f.Month));
            var fullFlow  = new List<DashboardMonthlyFlowDto>(FlowMonths);

            for (var i = 0; i < FlowMonths; i++)
            {
                var month = from.AddMonths(i);
                var key   = (month.Year, month.Month);

                fullFlow.Add(flowByKey.TryGetValue(key, out var hit)
                    ? hit
                    : new DashboardMonthlyFlowDto(
                        $"{month.Month:D2}/{month.Year}", month.Year, month.Month, 0m, 0m));
            }

            var alerts = BuildSystemAlerts(snap, now);

            return new DashboardDto(
                stats, snap.Budgets, snap.LowStock, fullFlow,
                snap.PendingApprovals, snap.ActivePicking,
                snap.RecentActivities, alerts, days, now);
        }

    private static decimal? ComputeTrendPercent(decimal current, decimal netDelta)
    {
        if (netDelta == 0m) return null;
        var baseline = current - netDelta;
        if (baseline <= 0m) return null;
        return Math.Round((netDelta / baseline) * 100m, 1);
    }

    private static List<DashboardAlertDto> BuildSystemAlerts(DashboardSnapshot snap, DateTime now)
    {
        var alerts = new List<DashboardAlertDto>();

        if (snap.UnavailableServices.Count > 0)
        {
            alerts.Add(new DashboardAlertDto(
                "partial-data",
                "warning",
                $"Some figures may be outdated: {string.Join(", ", snap.UnavailableServices)} is not responding.",
                "The last known values are shown and will refresh automatically.",
                now,
                null));
        }

        if (snap.PendingApprovalsCount > 0)
        {
            var latestAt = snap.PendingApprovals.FirstOrDefault()?.At ?? now;
            alerts.Add(new DashboardAlertDto(
                "pending-approvals",
                "warning",
                $"{snap.PendingApprovalsCount} issue request(s) pending approval.",
                "Click to open the Leader / GPS approval queue.",
                latestAt,
                "/approvals"));
        }

        if (snap.LowStockCount > 0)
        {
            var top = snap.LowStock.FirstOrDefault();
            var detail = top is not null
                ? $"Top alert: {top.MaterialCode} ({top.MaterialName}) at {top.WarehouseCode} has {top.OnHandQuantity:N0}/{top.MinStockLevel:N0} {top.UomCode}."
                : "Some materials require replenishment purchase orders.";
            alerts.Add(new DashboardAlertDto(
                "low-stock",
                "danger",
                $"{snap.LowStockCount} material(s) below minimum stock level.",
                detail,
                now,
                "#low-stock"));
        }

        if (snap.UnresolvedSapDiffsCount > 0 || snap.RejectedSapBatchesCount > 0)
        {
            var title = snap.UnresolvedSapDiffsCount > 0
                ? $"{snap.UnresolvedSapDiffsCount} unresolved SAP reconciliation variance(s)."
                : $"{snap.RejectedSapBatchesCount} SAP import batch(es) rejected in the last 30 days.";
            alerts.Add(new DashboardAlertDto(
                "sap-issues",
                "danger",
                title,
                "Accounting review and resolution required before closing the fiscal period.",
                snap.LatestSapIssueAt ?? now,
                "/sap"));
        }

        if (snap.FailedEmailsCount > 0)
        {
            alerts.Add(new DashboardAlertDto(
                "failed-emails",
                "warning",
                $"{snap.FailedEmailsCount} failed notification email(s) in queue.",
                "Check SMTP configuration or retry delivery in Email Queue.",
                snap.LatestEmailIssueAt ?? now,
                "/emails"));
        }

        if (snap.ActivePickingCount > 0)
        {
            var latestAt = snap.ActivePicking.FirstOrDefault()?.At ?? now;
            alerts.Add(new DashboardAlertDto(
                "active-picking",
                "info",
                $"{snap.ActivePickingCount} active picking session(s) in warehouse.",
                "Monitor QR scan progress and session hold expiration.",
                latestAt,
                "/picking"));
        }

        var openPeriod = snap.Budgets.FirstOrDefault();
        if (openPeriod is not null)
        {
            alerts.Add(new DashboardAlertDto(
                "open-budget-period",
                "info",
                $"Budget period {openPeriod.PeriodCode} is open ({openPeriod.PeriodStartDate:dd/MM} – {openPeriod.PeriodEndDate:dd/MM}).",
                $"Tracking budgets across {snap.Budgets.Count} department(s).",
                now,
                "/budgets"));
        }
        else if (alerts.Count == 0)
        {
            alerts.Add(new DashboardAlertDto(
                "system-healthy",
                "success",
                "System is operating normally with no active alerts.",
                "Inventory, approvals, and SAP synchronization are all healthy.",
                now,
                null));
        }

        return alerts;
    }
}
