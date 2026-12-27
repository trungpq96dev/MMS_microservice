namespace MMS.BuildingBlocks;

/// <summary>
/// Khóa phân tán dùng cho background worker (PickingClaimReaper, OutboxPublisher)
/// khi chạy nhiều instance API sau load balancer (QĐ-39).
/// </summary>
public interface IDistributedLock
{
    /// <summary>
    /// Thử lấy khóa. Trả về handle giải phóng khóa nếu thành công, null nếu
    /// instance khác đang giữ.
    /// </summary>
    Task<IAsyncDisposable?> TryAcquireAsync(
        string lockKey, TimeSpan ttl, CancellationToken ct = default);
}
