namespace MMS.Warehousing.Receiving;

public interface IInboundRequestRepository
{
    Task<InboundRequestDetailDto?> GetByIdAsync(int id, CancellationToken ct = default);

    Task<int> ChangeApprovalStatusAsync(
        int id, string expectedStatus, string newStatus, string? closingReason, DateTime now,
        CancellationToken ct = default);

    /// <summary>Giữ khóa dòng phiếu suốt giao dịch, để hai lần nhận hàng xếp hàng.</summary>
    Task LockAsync(int id, CancellationToken ct = default);

    /// <summary>
    /// Cộng phần vừa nhận vào một dòng. Trả 0 khi tổng sẽ vượt số yêu cầu —
    /// người gọi trả 409 thay vì ghi một con số không thể có.
    /// </summary>
    Task<int> MarkLineReceivedAsync(
        int detailId, decimal receivedQuantity, int? lotId,
        decimal rejectedQuantity = 0, decimal damagedQuantity = 0, CancellationToken ct = default);

    /// <summary>Ghi / xoá lý do nhận thiếu của một dòng (master ShortageReasons).</summary>
    Task<int> SetLineShortageReasonAsync(
        int detailId, int? shortageReasonId, CancellationToken ct = default);

    Task<int> UpdateReceivingProgressAsync(
        int id, string newReceivingStatus, int receivedByUserId, DateTime now, CancellationToken ct = default);

    Task<int> InsertExpectedPackageAsync(
        string packageNumber, int materialId, int warehouseId, int? binId,
        decimal quantity, DateTime createdAt, CancellationToken ct = default);

    Task<decimal> ActivateExpectedPackagesAsync(
        string requestNumber, int materialId, int lotId, decimal acceptedQuantity,
        DateTime now, CancellationToken ct = default);

    Task<int> CancelExpectedPackagesAsync(string requestNumber, CancellationToken ct = default);

    Task<int> InsertAvailablePackageAsync(
        string packageNumber, int materialId, int warehouseId, int? binId,
        int lotId, decimal quantity, DateTime receivedAt, CancellationToken ct = default);

    Task<IReadOnlyList<PackageDto>> GetPackagesAsync(string requestNumber, CancellationToken ct = default);
}
