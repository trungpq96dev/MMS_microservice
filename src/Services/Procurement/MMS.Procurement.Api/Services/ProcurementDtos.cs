namespace MMS.Procurement;

// =========================================================== PURCHASE REQUESTS (PR) ==

/// <summary>
/// Bộ lọc danh sách đề nghị mua. Mỗi cột text một thuộc tính riêng thay cho
/// một ô tìm kiếm gộp: ô gộp phải OR qua nhiều cột nên quét toàn bảng.
/// </summary>
public sealed class PurchaseRequestFilter
{
    public string? Status { get; set; }
    public int? WarehouseId { get; set; }
    public int? RequesterUserId { get; set; }

    public string? PrNumber { get; set; }
    public string? Purpose { get; set; }
    public string? Requester { get; set; }
}

public sealed record PurchaseRequestLineInput(
    int MaterialId,
    int? SuggestedSupplierId,
    decimal RequestedQuantity,
    decimal? EstimatedUnitPrice,
    string? Note);

public sealed record SavePurchaseRequestInput(
    int WarehouseId,
    DateOnly? RequiredDate,
    string Purpose,
    string? Notes,
    IReadOnlyList<PurchaseRequestLineInput> Lines);

public sealed record RejectPurchaseRequestInput(string Reason);

public sealed record ConvertPrToPoInput(
    int? DefaultSupplierId,
    DateOnly? ExpectedDate,
    bool AutoSubmit = false);

public sealed record PurchaseRequestListItemDto(
    int Id,
    string PrNumber,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    DateOnly? RequiredDate,
    string Purpose,
    string Status,
    string StatusLabel,
    decimal EstimatedAmount,
    string RequesterFullName,
    string? ApprovedByFullName,
    DateTime? ApprovedAt,
    int? ConvertedPurchaseOrderId,
    string? ConvertedPoNumber,
    int LineCount,
    DateTime CreatedAt);

public sealed record PurchaseRequestLineDto(
    int Id,
    int LineNumber,
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    int? SuggestedSupplierId,
    string? SupplierCode,
    string? SupplierName,
    decimal RequestedQuantity,
    decimal EstimatedUnitPrice,
    decimal LineAmount,
    string? Note);

public sealed record PurchaseRequestDetailDto(
    int Id,
    string PrNumber,
    int RequesterUserId,
    string RequesterFullName,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    DateOnly? RequiredDate,
    string Purpose,
    string Status,
    string StatusLabel,
    decimal EstimatedAmount,
    string? ApprovedByFullName,
    DateTime? ApprovedAt,
    string? RejectionReason,
    int? ConvertedPurchaseOrderId,
    string? ConvertedPoNumber,
    string? Notes,
    DateTime CreatedAt,
    IReadOnlyList<PurchaseRequestLineDto> Lines);

// =========================================================== PO MONTH (MONTHLY PLAN) ==

public sealed record MonthlyPlanItemInput(
    int MaterialId,
    int? SupplierId,
    decimal CurrentStockSnapshot,
    decimal MinStockLevel,
    decimal AvgMonthlyUsage,
    decimal SuggestedQuantity,
    decimal PlannedQuantity,
    decimal UnitPrice,
    string? Note);

public sealed record CreateMonthlyPlanInput(
    int PlanYear,
    int PlanMonth,
    int WarehouseId,
    string? Notes,
    IReadOnlyList<MonthlyPlanItemInput> Items);

public sealed record UpdateMonthlyPlanInput(
    string? Notes,
    IReadOnlyList<MonthlyPlanItemInput> Items);

public sealed record CreatePosFromMonthlyPlanInput(
    IReadOnlyList<int>? PlanItemIds,
    DateOnly? ExpectedDate,
    bool AutoSubmit = false);

public sealed record MonthlyPlanListItemDto(
    int Id,
    string PlanCode,
    int PlanYear,
    int PlanMonth,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    string Status,
    string StatusLabel,
    decimal TotalPlannedAmount,
    string? Notes,
    string CreatedByFullName,
    string? ApprovedByFullName,
    DateTime? ApprovedAt,
    DateTime CreatedAt,
    int ItemCount,
    decimal TotalPlannedQuantity,
    decimal TotalOrderedQuantity,
    decimal TotalReceivedQuantity,
    decimal OrderedPercent,
    decimal ReceivedPercent);

public sealed record MonthlyPlanItemDto(
    int Id,
    int PlanId,
    int? SupplierId,
    string? SupplierCode,
    string? SupplierName,
    string? SupplierEmail,
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    decimal CurrentStockSnapshot,
    decimal MinStockLevel,
    decimal AvgMonthlyUsage,
    decimal SuggestedQuantity,
    decimal PlannedQuantity,
    decimal UnitPrice,
    decimal PlannedAmount,
    decimal OrderedQuantity,
    decimal ReceivedQuantity,
    decimal RemainingToOrder,
    string? Note);

public sealed record MonthlyPlanLinkedPoDto(
    int Id,
    string PoNumber,
    string SupplierName,
    string Status,
    string StatusLabel,
    decimal TotalAmount,
    DateOnly OrderDate);

public sealed record MonthlyPlanLinkedInboundDto(
    int Id,
    string RequestNumber,
    string SupplierName,
    string Status,
    string StatusLabel,
    decimal TotalAmount,
    DateTime RequestDate);

public sealed record MonthlyPlanDetailDto(
    int Id,
    string PlanCode,
    int PlanYear,
    int PlanMonth,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    string Status,
    string StatusLabel,
    decimal TotalPlannedAmount,
    string? Notes,
    string CreatedByFullName,
    string? ApprovedByFullName,
    DateTime? ApprovedAt,
    DateTime CreatedAt,
    IReadOnlyList<MonthlyPlanItemDto> Items,
    IReadOnlyList<MonthlyPlanLinkedPoDto> LinkedOrders,
    IReadOnlyList<MonthlyPlanLinkedInboundDto> LinkedInbounds);
