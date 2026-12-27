namespace MMS.Warehousing;

/// <summary>
/// Lưu và truy vấn sai lệch nhận hàng (PO / Inbound / Transfer) và nhật ký lỗi quét Picking (v2).
/// </summary>
public interface IQualityExceptionRepository
{
    Task<int> InsertDiscrepancyAsync(
        string sourceType,
        int sourceId,
        string sourceNumber,
        int? sourceDetailId,
        int materialId,
        int warehouseId,
        int? packageId,
        decimal expectedQuantity,
        decimal acceptedQuantity,
        decimal rejectedQuantity,
        decimal damagedQuantity,
        string reason,
        int recordedByUserId,
        string? deviceId,
        DateTime createdAt,
        CancellationToken ct = default);

    Task<IReadOnlyList<ReceivingDiscrepancyDto>> GetDiscrepanciesBySourceAsync(
        string sourceType, int sourceId, CancellationToken ct = default);

    /// <summary>Đánh dấu kiện hàng bị hỏng (Damaged) để tuyệt đối không cộng vào tồn khả dụng.</summary>
    Task<int> MarkPackageDamagedAsync(int packageId, DateTime now, CancellationToken ct = default);

    Task<int> InsertPickingExceptionAsync(
        int? issueRequestId,
        string? requestNumber,
        string? packageNumber,
        string exceptionType,
        string errorCode,
        string message,
        int? userId,
        string? deviceId,
        string? ipAddress,
        DateTime createdAt,
        CancellationToken ct = default);

    Task<IReadOnlyList<PickingExceptionLogDto>> GetPickingExceptionsByRequestAsync(
        int issueRequestId, CancellationToken ct = default);
}
