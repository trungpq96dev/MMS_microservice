namespace MMS.Procurement.Features.MonthlyPlans;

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
