namespace MMS.Warehouse.Features.Receiving;

public interface IReceivingDiscrepancyRepository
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
}
