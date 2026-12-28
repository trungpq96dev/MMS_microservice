namespace MMS.Requisition.Features.IssueRequests;

/// <summary>Một dòng trong danh sách yêu cầu xuất.</summary>
public sealed record IssueRequestListItemDto(
    int Id,
    string RequestNumber,
    string? RequesterFullName,
    string? DepartmentCode,
    string? DepartmentName,
    string? WarehouseCode,
    DateTime RequestDate,
    string Purpose,
    string ApprovalStatus,
    string FulfillmentStatus,
    decimal TotalAmount,
    decimal BudgetAmount,
    int LineCount,
    string? LeaderUserName = null,
    string? LeaderFullName = null,
    DateTime? LeaderApprovedAt = null,
    DateTime? GpsApprovedAt = null,
    string? GpsDecision = null);

/// <summary>Chi tiết yêu cầu xuất kèm dòng vật tư và lịch sử phê duyệt.</summary>
public sealed record IssueRequestDetailDto(
    int Id,
    string RequestNumber,
    int RequesterUserId,
    string? RequesterUserName,
    string? RequesterFullName,
    int DepartmentId,
    string? DepartmentCode,
    string? DepartmentName,
    int WarehouseId,
    string? WarehouseCode,
    string? WarehouseName,
    int BudgetPeriodId,
    string? BudgetPeriodCode,
    DateTime RequestDate,
    DateOnly? RequiredDate,
    string Purpose,
    string? Notes,
    string ApprovalStatus,
    string FulfillmentStatus,
    decimal TotalAmount,
    decimal BudgetAmount,
    decimal IssuedAmount,
    DateTime? SubmittedAt,
    DateTime? CompletedAt,
    string? ClosingReason,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    string RowVersion,
    IReadOnlyList<IssueRequestLineDto> Lines,
    IReadOnlyList<IssueApprovalDto> Approvals,
    string? LeaderUserName = null,
    string? LeaderFullName = null,
    DateTime? LeaderApprovedAt = null,
    DateTime? GpsApprovedAt = null,
    decimal? DepartmentBudgetAllocated = null,
    decimal? DepartmentBudgetAvailable = null,
    decimal? DepartmentBudgetUsed = null,
    decimal? DepartmentBudgetReserved = null,
    int? CostCenterId = null,
    string? CostCenterCode = null,
    string? CostCenterName = null,
    int? WbsCodeId = null,
    string? WbsCode = null,
    string? WbsName = null,
    string? CancelRejectedBecause = null);

/// <summary>Một dòng vật tư của yêu cầu xuất.</summary>
public sealed record IssueRequestLineDto(
    int Id,
    int LineNumber,
    int MaterialId,
    string? MaterialCode,
    string? MaterialName,
    string? UomCode,
    int WarehouseId,
    string? WarehouseCode,
    decimal RequestedQuantity,
    decimal IssuedQuantity,
    decimal RemainingQuantity,
    decimal UnitPrice,
    decimal TotalAmount,
    DateOnly? RequiredDate,
    bool BudgetRequired,
    bool PackingRequired,
    bool FifoRequired,
    decimal MasterMaterialSize,
    string? Note);

/// <summary>Một lượt phê duyệt trong lịch sử.</summary>
public sealed record IssueApprovalDto(
    int Id,
    string ApprovalLevel,
    int ApproverUserId,
    string ApproverUserName,
    string Decision,
    string? Comment,
    DateTime CreatedAt);

/// <summary>Dòng vật tư do client gửi khi tạo/sửa yêu cầu.</summary>
public sealed record IssueRequestLineInput(
    int MaterialId,
    decimal RequestedQuantity,
    DateOnly? RequiredDate,
    string? Note);

/// <summary>Tạo yêu cầu xuất mới (luôn ở trạng thái Draft).</summary>
public sealed record CreateIssueRequestRequest(
    int WarehouseId,
    DateOnly? RequiredDate,
    string Purpose,
    string? Notes,
    IReadOnlyList<IssueRequestLineInput> Lines,
    int? CostCenterId = null,
    int? WbsCodeId = null);

/// <summary>Sửa yêu cầu xuất khi còn là bản nháp.</summary>
public sealed record UpdateIssueRequestRequest(
    int WarehouseId,
    DateOnly? RequiredDate,
    string Purpose,
    string? Notes,
    IReadOnlyList<IssueRequestLineInput> Lines,
    string RowVersion,
    int? CostCenterId = null,
    int? WbsCodeId = null);

/// <summary>Quyết định phê duyệt. Reject bắt buộc có lý do.</summary>
public sealed record ApprovalDecisionRequest(string? Comment);

/// <summary>Hủy yêu cầu, bắt buộc có lý do (OQ-02).</summary>
public sealed record CancelIssueRequestRequest(string Reason);
