namespace MMS.Procurement;

/// <summary>
/// Truy vấn Stored Procedures cho Yêu cầu đặt hàng (PR) và Kế hoạch đặt hàng theo tháng (PO Month).
/// </summary>
public interface IProcurementPlanRepository
{
    // --- Purchase Requests (PR) ---

    Task<string> NextPrNumberAsync(DateTime now, CancellationToken ct = default);

    Task<PagedResult<PurchaseRequestListItemDto>> SearchPurchaseRequestsAsync(
        PagedQuery query, PurchaseRequestFilter filter, CancellationToken ct = default);

    Task<PurchaseRequestDetailDto?> GetPurchaseRequestByIdAsync(int id, CancellationToken ct = default);

    Task<int> InsertPurchaseRequestAsync(
        string prNumber, int requesterUserId, int warehouseId, DateOnly? requiredDate,
        string purpose, string status, decimal estimatedAmount, string? notes, CancellationToken ct = default);

    Task<int> UpdatePurchaseRequestAsync(
        int id, int warehouseId, DateOnly? requiredDate, string purpose,
        decimal estimatedAmount, string? notes, CancellationToken ct = default);

    Task DeletePurchaseRequestDetailsAsync(int purchaseRequestId, CancellationToken ct = default);

    Task<int> InsertPurchaseRequestDetailAsync(
        int purchaseRequestId, int lineNumber, int materialId, int? suggestedSupplierId,
        decimal requestedQuantity, decimal estimatedUnitPrice, decimal lineAmount, string? note,
        CancellationToken ct = default);

    Task<int> ChangePurchaseRequestStatusAsync(
        int id, string fromStatus, string toStatus, int? actorUserId,
        string? reason, int? convertedPoId, DateTime now, CancellationToken ct = default);

    // --- PO Month (Monthly Purchase Plans) ---

    Task<string> NextPlanCodeAsync(int year, int month, CancellationToken ct = default);

    Task<IReadOnlyList<MonthlyPlanListItemDto>> SearchMonthlyPlansAsync(
        int? year, int? month, int? warehouseId, string? status, CancellationToken ct = default);

    Task<MonthlyPlanDetailDto?> GetMonthlyPlanByIdAsync(int id, CancellationToken ct = default);

    Task<int> InsertMonthlyPlanAsync(
        string planCode, int year, int month, int warehouseId,
        decimal totalPlannedAmount, string? notes, int createdByUserId, CancellationToken ct = default);

    Task<int> UpdateMonthlyPlanAsync(
        int id, decimal totalPlannedAmount, string? notes, CancellationToken ct = default);

    Task DeleteMonthlyPlanItemsAsync(int planId, CancellationToken ct = default);

    Task<int> InsertMonthlyPlanItemAsync(
        int planId, int? supplierId, int materialId,
        decimal currentStock, decimal minStockLevel, decimal avgMonthlyUsage,
        decimal suggestedQuantity, decimal plannedQuantity, decimal unitPrice,
        decimal plannedAmount, string? note, CancellationToken ct = default);

    Task<int> ChangeMonthlyPlanStatusAsync(
        int id, string fromStatus, string toStatus, int? actorUserId, DateTime now, CancellationToken ct = default);

    /// <summary>
    /// Gắn một dòng PO vào dòng kế hoạch và cộng phần đã đặt. Trả 0 khi tổng
    /// sẽ vượt số đã lên kế hoạch — người gọi trả 409 (E34).
    /// </summary>
    Task<int> AddOrderLinkAsync(int planItemId, int purchaseOrderDetailId, decimal quantity, CancellationToken ct = default);

    /// <summary>
    /// Trả lại phần đã đặt của mọi dòng kế hoạch mà một PO đang giữ, rồi xóa
    /// các liên kết. Gọi khi hủy đơn, hoặc trước khi thay toàn bộ dòng hàng.
    /// </summary>
    Task<int> ReleaseOrderLinksForOrderAsync(int purchaseOrderId, CancellationToken ct = default);

    /// <summary>
    /// Các liên kết kế hoạch mà một PO đang giữ, kèm vật tư của dòng PO — đọc
    /// trước khi xóa dòng hàng để dựng lại được theo vật tư.
    /// </summary>
    Task<IReadOnlyList<PlanOrderLink>> GetOrderLinksForOrderAsync(int purchaseOrderId, CancellationToken ct = default);

    /// <summary>Như <see cref="AddOrderLinkAsync"/>, cho một dòng phiếu nhập.</summary>
    Task<int> AddInboundLinkAsync(int planItemId, int inboundRequestDetailId, decimal quantity, CancellationToken ct = default);

    Task<IReadOnlyList<PlanOrderLink>> GetInboundLinksAsync(int inboundRequestId, CancellationToken ct = default);

    /// <summary>Bỏ hẳn liên kết trước khi ghi lại các dòng của phiếu nháp.</summary>
    Task<int> RemoveInboundLinksAsync(int inboundRequestId, CancellationToken ct = default);

    /// <summary>Phiếu đã hủy chỉ giữ phần đã nhận, còn lại trả về kế hoạch. Gọi lặp lại vẫn đúng.</summary>
    Task<int> SyncInboundLinksAsync(int inboundRequestId, CancellationToken ct = default);
}

/// <summary>Một liên kết dòng kế hoạch - dòng PO.</summary>
public sealed record PlanOrderLink(int PlanItemId, int MaterialId, decimal Quantity);
