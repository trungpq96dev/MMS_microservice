using System.Collections.Concurrent;

namespace MMS.Reporting;

public sealed class ServiceEndpoints
{
    public const string SectionName = "Services";

    public string Warehouse { get; set; } = "";
    public string Requisition { get; set; } = "";
    public string Notification { get; set; } = "";
}

/// <summary>
/// Hỏi mỗi service phần của nó rồi ghép lại, bằng chính token của người xem.
/// Service nào không trả lời kịp thì dùng số liệu gần nhất và ghi rõ trong cảnh
/// báo: trang tổng quan không được chết theo một service.
/// </summary>
public sealed class DashboardComposer(
    IHttpClientFactory clients, IHttpContextAccessor http, IUnitOfWork uow, ILogger<DashboardComposer> logger) : IDashboardRepository
{
    public const string ClientName = "dashboard";

    private static readonly ConcurrentDictionary<string, object> LastKnown = new();

    public async Task<DashboardSnapshot> GetSnapshotAsync(
        DateTime fromUtc, int listSize, int days = 7, CancellationToken ct = default)
    {
        var unavailable = new ConcurrentBag<string>();
        var query       = $"?days={days}&listSize={listSize}&fromUtc={fromUtc:yyyy-MM-ddTHH:mm:ssZ}";

        var warehouseTask    = FetchAsync<WarehouseDashboardSlice>(nameof(ServiceEndpoints.Warehouse), query, days, unavailable, ct);
        var requisitionTask  = FetchAsync<RequisitionDashboardSlice>(nameof(ServiceEndpoints.Requisition), query, days, unavailable, ct);
        var notificationTask = FetchAsync<NotificationDashboardSlice>(nameof(ServiceEndpoints.Notification), query, days, unavailable, ct);
        await Task.WhenAll(warehouseTask, requisitionTask, notificationTask);

        var w = await warehouseTask    ?? new WarehouseDashboardSlice(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, null, [], [], []);
        var q = await requisitionTask  ?? new RequisitionDashboardSlice(0, 0, [], []);
        var n = await notificationTask ?? new NotificationDashboardSlice(0, null);

        return new DashboardSnapshot(
            w.ActiveMaterials, w.StockedMaterialCount, w.InventoryQuantity, w.InventoryValue,
            q.PendingApprovalsCount, q.NewPendingInWindow, w.ActivePickingCount, w.LowStockCount, w.NetQtyDelta, w.NetValueDelta,
            w.UnresolvedSapDiffsCount, w.RejectedSapBatchesCount, w.LatestSapIssueAt, n.FailedEmailsCount, n.LatestEmailIssueAt,
            q.Budgets, w.LowStock,
            [.. w.MonthlyFlow.Select(f => new DashboardMonthlyFlowDto(
                $"{f.Month:D2}/{f.Year}", f.Year, f.Month, f.ReceivedQuantity, f.IssuedQuantity))],
            [.. q.PendingApprovals.Select(r => new DashboardTaskDto(
                r.EntityId, r.Number, r.Title, r.Status,
                r.Status == "Submitted" ? "Pending Leader Approval" : "Pending GPS Approval",
                r.ActorName, DateTime.SpecifyKind(r.At, DateTimeKind.Utc), null,
                $"/issue-requests/{r.EntityId}"))],
            [.. w.ActivePicking.Select(r => new DashboardTaskDto(
                r.EntityId, r.Number, r.Title, "Picking", "Picking in Progress",
                r.ActorName, DateTime.SpecifyKind(r.At, DateTimeKind.Utc),
                DateTime.SpecifyKind(r.ExpiresAt, DateTimeKind.Utc),
                $"/picking/{r.EntityId}"))],
            await RecentActivitiesAsync(ct),
            [.. unavailable.Order()]);
    }

    private async Task<T?> FetchAsync<T>(
        string service, string query, int days, ConcurrentBag<string> unavailable, CancellationToken ct) where T : class
    {
        var key = $"{service}:{days}";

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "internal/dashboard" + query);
            request.Headers.TryAddWithoutValidation("Authorization", http.HttpContext!.Request.Headers.Authorization.ToString());

            using var response = await clients.CreateClient(ClientName + service).SendAsync(request, ct);
            response.EnsureSuccessStatusCode();

            var slice = (await response.Content.ReadFromJsonAsync<T>(ct))!;
            LastKnown[key] = slice;
            return slice;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Không lấy được số liệu dashboard từ {Service}: {Error}", service, ex.Message);
            unavailable.Add(service);
            return LastKnown.TryGetValue(key, out var last) ? (T)last : null;
        }
    }

    private async Task<IReadOnlyList<DashboardActivityDto>> RecentActivitiesAsync(CancellationToken ct) =>
        (await uow.QueryAsync<ActivityRow>(
            """
            SELECT TOP (8) a.Id, a.Action, a.EntityType, a.EntityId,
                   COALESCE(u.FullName, a.UserName, N'Hệ thống') AS ActorName, a.Description, a.CreatedAt
            FROM dbo.AuditLogs a
            LEFT JOIN dbo.UserReplicas u ON u.Id = a.UserId
            WHERE a.Action NOT IN (N'Login', N'LoginFailed', N'Logout', N'TokenRefresh')
            ORDER BY a.CreatedAt DESC, a.Id DESC;
            """, null, ct)).Select(MapActivity).ToList();

    private static DashboardActivityDto MapActivity(ActivityRow row)
    {
        var description = string.IsNullOrWhiteSpace(row.Description)
            ? $"{row.Action} {AuditEntityTypes.Label(row.EntityType)}"
            : row.Description.Trim();

        var tone = row.Action switch
        {
            AuditActions.Approve or AuditActions.CompleteIssue or AuditActions.ConfirmReceiving
                or AuditActions.TransferReceive or AuditActions.Activate => "success",
            AuditActions.Reject or AuditActions.Cancel or AuditActions.Deactivate
                or AuditActions.PickingForceRelease or AuditActions.PickingAutoRelease => "danger",
            AuditActions.Submit or AuditActions.PoSend or AuditActions.TransferDispatch
                or AuditActions.BudgetReserve or AuditActions.BudgetAdjust => "warning",
            _ => "info"
        };

        string? route = null;
        if (int.TryParse(row.EntityId, out var numericId))
        {
            route = row.EntityType switch
            {
                AuditEntityTypes.IssueRequest  => $"/issue-requests/{numericId}",
                AuditEntityTypes.PurchaseOrder => $"/purchase-orders/{numericId}",
                AuditEntityTypes.StockTransfer => $"/transfers/{numericId}",
                AuditEntityTypes.Material      => "/materials",
                AuditEntityTypes.Department    => "/departments",
                AuditEntityTypes.Warehouse     => "/warehouses",
                AuditEntityTypes.Supplier      => "/master/suppliers",
                AuditEntityTypes.User          => "/master/users",
                AuditEntityTypes.SapImportBatch or AuditEntityTypes.FiscalPeriod => "/sap",
                AuditEntityTypes.DepartmentBudget => "/budgets",
                _ => null
            };
        }

        return new DashboardActivityDto(
            row.Id,
            row.Action,
            row.EntityType,
            row.EntityId,
            row.ActorName,
            description,
            DateTime.SpecifyKind(row.CreatedAt, DateTimeKind.Utc),
            tone,
            route);
    }

    private sealed class ActivityRow
    {
        public long Id { get; set; }
        public string Action { get; set; } = string.Empty;
        public string EntityType { get; set; } = string.Empty;
        public string? EntityId { get; set; }
        public string ActorName { get; set; } = string.Empty;
        public string? Description { get; set; }
        public DateTime CreatedAt { get; set; }
    }
}
