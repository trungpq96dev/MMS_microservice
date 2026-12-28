namespace MMS.Procurement.Features.MonthlyPlans;

public interface IMonthlyPlanRepository
{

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
