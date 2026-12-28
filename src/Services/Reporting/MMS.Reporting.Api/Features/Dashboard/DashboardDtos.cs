namespace MMS.Reporting.Features.Dashboard;

/// <summary>Một con số KPI lớn trên đầu màn hình tổng quan.</summary>
public sealed record DashboardStatDto(
    string Key,
    string Label,
    decimal Value,
    string Format,
    string Hint,
    decimal? TrendPercent = null,
    string? SubValue = null);

/// <summary>Một tháng trong biểu đồ nhập/xuất.</summary>
public sealed record DashboardMonthlyFlowDto(
    string MonthLabel,
    int Year,
    int Month,
    decimal ReceivedQuantity,
    decimal IssuedQuantity);

/// <summary>Một việc đang chờ xử lý: yêu cầu chờ duyệt hoặc phiên lấy hàng đang mở.</summary>
public sealed record DashboardTaskDto(
    int EntityId,
    string Number,
    string Title,
    string Status,
    string StatusLabel,
    string ActorName,
    DateTime At,
    DateTime? DueAt,
    string Route);

/// <summary>Một sự kiện nghiệp vụ gần đây từ AuditLog.</summary>
public sealed record DashboardActivityDto(
    long Id,
    string Action,
    string EntityType,
    string? EntityId,
    string ActorName,
    string Description,
    DateTime At,
    string Tone,
    string? Route);

/// <summary>Một thông báo/cảnh báo hệ thống tổng hợp từ dữ liệu thực.</summary>
public sealed record DashboardAlertDto(
    string Id,
    string Severity,
    string Title,
    string Detail,
    DateTime At,
    string? Route);

/// <summary>Toàn bộ màn hình tổng quan trong một lần gọi duy nhất (spec 15.1).</summary>
public sealed record DashboardDto(
    IReadOnlyList<DashboardStatDto> Stats,
    IReadOnlyList<DashboardBudgetDto> Budgets,
    IReadOnlyList<DashboardLowStockDto> LowStock,
    IReadOnlyList<DashboardMonthlyFlowDto> MonthlyFlow,
    IReadOnlyList<DashboardTaskDto> PendingApprovals,
    IReadOnlyList<DashboardTaskDto> ActivePicking,
    IReadOnlyList<DashboardActivityDto> RecentActivities,
    IReadOnlyList<DashboardAlertDto> SystemAlerts,
    int Days,
    DateTime GeneratedAt);
