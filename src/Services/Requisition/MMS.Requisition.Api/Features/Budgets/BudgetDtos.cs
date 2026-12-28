namespace MMS.Requisition.Features.Budgets;

/// <summary>Kỳ ngân sách.</summary>
public sealed record BudgetPeriodDto(
    int Id,
    string Code,
    string Name,
    DateOnly StartDate,
    DateOnly EndDate,
    string Status);

/// <summary>
/// Ngân sách một phòng ban trong một kỳ, đủ sáu con số spec 4.2 yêu cầu
/// phân biệt.
/// </summary>
public sealed record DepartmentBudgetDto(
    int Id,
    int DepartmentId,
    string? DepartmentCode,
    string? DepartmentName,
    int BudgetPeriodId,
    string? BudgetPeriodCode,
    decimal BudgetAmount,
    decimal AdjustedAmount,
    decimal ReservedAmount,
    decimal UsedAmount,
    decimal RefundedAmount,
    decimal AvailableAmount);

/// <summary>Một dòng sổ cái ngân sách.</summary>
public sealed record BudgetTransactionDto(
    long Id,
    string TransactionType,
    decimal Amount,
    int? IssueRequestId,
    string? RequestNumber,
    string? ReferenceNo,
    string? Reason,
    decimal BalanceAfter,
    string? CreatedByUserName,
    DateTime CreatedAt);

/// <summary>
/// Kết quả xem trước ngân sách trước khi submit: cho Requester thấy có đủ tiền
/// không ngay tại màn hình tạo request, nhưng quyết định thật vẫn do Backend
/// chốt lúc Leader approve.
/// </summary>
public sealed record BudgetPreviewDto(
    int DepartmentId,
    string? DepartmentName,
    int BudgetPeriodId,
    string? BudgetPeriodCode,
    decimal AvailableAmount,
    decimal RequiredAmount,
    decimal ShortfallAmount,
    bool IsSufficient,
    bool HasBudgetRecord);

/// <summary>Một dòng đối soát số dư với sổ cái.</summary>
public sealed record BudgetReconciliationDto(
    int DepartmentBudgetId,
    string DepartmentCode,
    decimal BalanceCommitted,
    decimal LedgerCommitted,
    decimal BalanceRefunded,
    decimal LedgerRefunded,
    decimal BalanceAdjusted,
    decimal LedgerAdjusted,
    bool IsMatched);

/// <summary>Yêu cầu điều chỉnh ngân sách của kế toán.</summary>
public sealed record AdjustBudgetRequest(
    int DepartmentId,
    int BudgetPeriodId,
    decimal Amount,
    string Reason);

/// <summary>Ngân sách gốc cấp cho một phòng ban trong một kỳ.</summary>
public sealed record BudgetAllocationInput(int DepartmentId, decimal Amount);

/// <summary>Mở kỳ ngân sách của một năm. Phòng không có trong danh sách thì chưa được cấp.</summary>
public sealed record OpenBudgetPeriodRequest(int Year, IReadOnlyList<BudgetAllocationInput> Allocations);

/// <summary>Cấp ngân sách cho phòng còn thiếu trong một kỳ đã mở.</summary>
public sealed record AllocateBudgetRequest(IReadOnlyList<BudgetAllocationInput> Allocations);

public sealed record CostCenterDto(
    int Id,
    string Code,
    string Name,
    int DepartmentId,
    string DepartmentCode,
    string DepartmentName,
    bool IsDefault,
    string ContactName,
    string ContactEmail,
    string? ContactPhone);

public sealed record WbsCodeDto(
    int Id,
    string Code,
    string Name,
    string Category,
    int CostCenterId,
    string CostCenterCode,
    string CostCenterName,
    int DepartmentId,
    string DepartmentCode,
    string DepartmentName,
    decimal MonthlyBudget,
    string ContactName,
    string ContactEmail,
    string? ContactPhone,
    DateOnly ValidFrom,
    DateOnly ValidTo);

public sealed record CreateWbsCodeRequest(
    string Code,
    string Name,
    string Category,
    int CostCenterId,
    int DepartmentId,
    decimal MonthlyBudget,
    string ContactName,
    string ContactEmail,
    string? ContactPhone,
    DateOnly? ValidFrom = null,
    DateOnly? ValidTo = null);

public sealed record MonthlyBudgetCheckDto(
    int WbsCodeId,
    string WbsCode,
    string WbsName,
    string Category,
    int CostCenterId,
    string CostCenterCode,
    string CostCenterName,
    int DepartmentId,
    string DepartmentCode,
    string DepartmentName,
    string YearMonth,
    decimal MonthlyBudget,
    decimal ReservedAmount,
    decimal UsedAmount,
    decimal RemainingAmount,
    int RequestCount,
    string ContactName,
    string ContactEmail,
    string? ContactPhone,
    int TopUpRequestCount);

public sealed record WbsUsageTraceDto(
    string WbsCode,
    string WbsName,
    string CostCenterCode,
    string CostCenterName,
    int DepartmentId,
    string DepartmentCode,
    string DepartmentName,
    int IssueRequestId,
    string RequestNumber,
    DateTime RequestDate,
    string ApprovalStatus,
    string FulfillmentStatus,
    string RequesterFullName,
    int IssueRequestDetailId,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    decimal RequestedQuantity,
    decimal IssuedQuantity,
    decimal UnitPrice,
    decimal BudgetAmount,
    decimal IssuedAmount,
    bool BudgetRequired);

public sealed record BudgetTopUpRequestInput(
    string YearMonth,
    int DepartmentId,
    int? CostCenterId,
    int? WbsCodeId,
    decimal RequestedAmount,
    string Reason);

public sealed record BudgetTopUpRequestResultDto(
    int Id,
    string YearMonth,
    string ContactName,
    string ContactEmail,
    decimal RequestedAmount,
    bool EmailSent);
