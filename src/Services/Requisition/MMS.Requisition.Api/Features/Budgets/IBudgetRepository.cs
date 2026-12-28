namespace MMS.Requisition.Features.Budgets;

public interface IBudgetRepository
{
    Task<BudgetPeriod?> GetOpenPeriodAsync(DateOnly onDate, CancellationToken ct = default);

    Task<BudgetPeriod?> GetPeriodByIdAsync(int periodId, CancellationToken ct = default);

    Task<IReadOnlyList<BudgetPeriod>> GetPeriodsAsync(CancellationToken ct = default);

    /// <summary>
    /// Đọc mọi kỳ và giữ khóa tới hết transaction, để việc mở kỳ và cấp ngân sách
    /// phải xếp hàng. Bắt buộc gọi trong transaction đang mở.
    /// </summary>
    Task<IReadOnlyList<BudgetPeriod>> GetPeriodsForUpdateAsync(CancellationToken ct = default);

    Task<int> InsertPeriodAsync(BudgetPeriod period, CancellationToken ct = default);

    /// <summary>Trả về Id dòng ngân sách; 0 khi phòng ban không có hoặc đã ngừng dùng.</summary>
    Task<int> InsertAllocationAsync(
        int departmentId, int periodId, decimal amount, CancellationToken ct = default);

    Task<PagedResult<DepartmentBudget>> SearchAsync(
        PagedQuery query, int? periodId, int? departmentId, CancellationToken ct = default);

    Task<DepartmentBudget?> GetAsync(int departmentId, int periodId, CancellationToken ct = default);

    /// <summary>
    /// Đọc số dư và giữ khóa ghi tới hết transaction (UPDLOCK, ROWLOCK).
    /// Hai người cùng approve thì người thứ hai phải xếp hàng chờ, nên không có
    /// chuyện cả hai cùng đọc thấy "đủ tiền" rồi cùng trừ (spec 19.2).
    /// Bắt buộc gọi trong transaction đang mở.
    /// </summary>
    Task<DepartmentBudget?> GetForUpdateAsync(
        int departmentId, int periodId, CancellationToken ct = default);

    /// <summary>Cộng dồn các cột số dư. Trả về số dòng bị ảnh hưởng.</summary>
    Task<int> ApplyAmountsAsync(
        int departmentBudgetId,
        decimal reservedDelta,
        decimal usedDelta,
        decimal refundedDelta,
        decimal adjustedDelta,
        CancellationToken ct = default);

    Task<long> InsertTransactionAsync(BudgetTransaction transaction, CancellationToken ct = default);

    Task<bool> HasTransactionAsync(
        int issueRequestId, string transactionType, CancellationToken ct = default);

    Task<PagedResult<BudgetTransaction>> SearchTransactionsAsync(
        PagedQuery query, int departmentBudgetId, string? transactionType, CancellationToken ct = default);

    /// <summary>
    /// Đối soát: so số dư trên DepartmentBudgets với tổng sổ cái.
    /// Trả về danh sách rỗng khi mọi dòng đều khớp.
    /// </summary>
    Task<IReadOnlyList<BudgetReconciliationRow>> ReconcileAsync(
        int? periodId, int? departmentId = null, CancellationToken ct = default);

    Task<IReadOnlyList<MonthlyBudgetCheckRow>> GetMonthlyCheckAsync(
        string yearMonth, int? departmentId, string? search, CancellationToken ct = default);

    Task<IReadOnlyList<WbsUsageTraceRow>> GetWbsUsageTraceAsync(
        string? yearMonth,
        int? departmentId,
        string? costCenterCode,
        string? wbsCode,
        string? requestNumber,
        string? material,
        CancellationToken ct = default);

    Task<IReadOnlyList<CostCenterRow>> GetCostCentersAsync(
        int? departmentId, CancellationToken ct = default);

    Task<IReadOnlyList<WbsCodeRow>> GetWbsCodesAsync(
        int? departmentId, int? costCenterId, CancellationToken ct = default);

    Task<int> CreateWbsCodeAsync(
        string code,
        string name,
        string category,
        int costCenterId,
        int departmentId,
        decimal monthlyBudget,
        string contactName,
        string contactEmail,
        string? contactPhone,
        DateOnly validFrom,
        DateOnly validTo,
        CancellationToken ct = default);

    Task<int> CreateTopUpRequestAsync(
        string yearMonth,
        int departmentId,
        int? costCenterId,
        int? wbsCodeId,
        decimal requestedAmount,
        string reason,
        string contactName,
        string contactEmail,
        int requestedByUserId,
        CancellationToken ct = default);

    Task SetIssueRequestCostTrackingAsync(
        int issueRequestId, int? costCenterId, int? wbsCodeId, CancellationToken ct = default);

    Task<IssueRequestCostTrackingRow?> GetIssueRequestCostTrackingAsync(
        int issueRequestId, CancellationToken ct = default);
}

/// <summary>
/// Kết quả đối soát một dòng ngân sách với sổ cái.
///
/// Hằng đẳng thức phải luôn đúng:
///   ReservedAmount + UsedAmount = tổng(Reserve) + tổng(Consume) - tổng(Refund)
///   RefundedAmount              = tổng(Refund)
///   AdjustedAmount              = tổng(Adjustment)
/// Refund vừa nhả phần giữ chỗ vừa cộng vào cột đã hoàn, nên nó trừ ở vế cam kết
/// và cộng ở vế đã hoàn — không trừ hai lần.
/// </summary>
public sealed class BudgetReconciliationRow
{
    public int     DepartmentBudgetId { get; set; }
    public string  DepartmentCode { get; set; } = string.Empty;
    public decimal BalanceCommitted { get; set; }
    public decimal LedgerCommitted { get; set; }
    public decimal BalanceRefunded { get; set; }
    public decimal LedgerRefunded { get; set; }
    public decimal BalanceAdjusted { get; set; }
    public decimal LedgerAdjusted { get; set; }

    public bool IsMatched =>
        BalanceCommitted == LedgerCommitted
        && BalanceRefunded == LedgerRefunded
        && BalanceAdjusted == LedgerAdjusted;
}

public sealed class CostCenterRow
{
    public int     Id { get; set; }
    public string  Code { get; set; } = string.Empty;
    public string  Name { get; set; } = string.Empty;
    public int     DepartmentId { get; set; }
    public string  DepartmentCode { get; set; } = string.Empty;
    public string  DepartmentName { get; set; } = string.Empty;
    public bool    IsDefault { get; set; }
    public string  ContactName { get; set; } = string.Empty;
    public string  ContactEmail { get; set; } = string.Empty;
    public string? ContactPhone { get; set; }
}

public sealed class WbsCodeRow
{
    public int      Id { get; set; }
    public string   Code { get; set; } = string.Empty;
    public string   Name { get; set; } = string.Empty;
    public string   Category { get; set; } = "OPX";
    public int      CostCenterId { get; set; }
    public string   CostCenterCode { get; set; } = string.Empty;
    public string   CostCenterName { get; set; } = string.Empty;
    public int      DepartmentId { get; set; }
    public string   DepartmentCode { get; set; } = string.Empty;
    public string   DepartmentName { get; set; } = string.Empty;
    public decimal  MonthlyBudget { get; set; }
    public string   ContactName { get; set; } = string.Empty;
    public string   ContactEmail { get; set; } = string.Empty;
    public string?  ContactPhone { get; set; }
    public DateTime ValidFrom { get; set; }
    public DateTime ValidTo { get; set; }
}

public sealed class MonthlyBudgetCheckRow
{
    public int     WbsCodeId { get; set; }
    public string  WbsCode { get; set; } = string.Empty;
    public string  WbsName { get; set; } = string.Empty;
    public string  Category { get; set; } = "OPX";
    public int     CostCenterId { get; set; }
    public string  CostCenterCode { get; set; } = string.Empty;
    public string  CostCenterName { get; set; } = string.Empty;
    public int     DepartmentId { get; set; }
    public string  DepartmentCode { get; set; } = string.Empty;
    public string  DepartmentName { get; set; } = string.Empty;
    public string  YearMonth { get; set; } = string.Empty;
    public decimal MonthlyBudget { get; set; }
    public decimal ReservedAmount { get; set; }
    public decimal UsedAmount { get; set; }
    public decimal RemainingAmount { get; set; }
    public int     RequestCount { get; set; }
    public string  ContactName { get; set; } = string.Empty;
    public string  ContactEmail { get; set; } = string.Empty;
    public string? ContactPhone { get; set; }
    public int     TopUpRequestCount { get; set; }
}

public sealed class WbsUsageTraceRow
{
    public string   WbsCode { get; set; } = string.Empty;
    public string   WbsName { get; set; } = string.Empty;
    public string   CostCenterCode { get; set; } = string.Empty;
    public string   CostCenterName { get; set; } = string.Empty;
    public int      DepartmentId { get; set; }
    public string   DepartmentCode { get; set; } = string.Empty;
    public string   DepartmentName { get; set; } = string.Empty;
    public int      IssueRequestId { get; set; }
    public string   RequestNumber { get; set; } = string.Empty;
    public DateTime RequestDate { get; set; }
    public string   ApprovalStatus { get; set; } = string.Empty;
    public string   FulfillmentStatus { get; set; } = string.Empty;
    public string   RequesterFullName { get; set; } = string.Empty;
    public int      IssueRequestDetailId { get; set; }
    public string   MaterialCode { get; set; } = string.Empty;
    public string   MaterialName { get; set; } = string.Empty;
    public string   UomCode { get; set; } = string.Empty;
    public decimal  RequestedQuantity { get; set; }
    public decimal  IssuedQuantity { get; set; }
    public decimal  UnitPrice { get; set; }
    public decimal  BudgetAmount { get; set; }
    public decimal  IssuedAmount { get; set; }
    public bool     BudgetRequired { get; set; }
}

public sealed class IssueRequestCostTrackingRow
{
    public int?    CostCenterId { get; set; }
    public string? CostCenterCode { get; set; }
    public string? CostCenterName { get; set; }
    public int?    WbsCodeId { get; set; }
    public string? WbsCode { get; set; }
    public string? WbsName { get; set; }
}
