namespace MMS.Procurement.Features.PurchaseOrders;

public interface IPurchaseOrderRepository
{
    // ------------------------------------------------------- đơn mua hàng --

    Task<PagedResult<PurchaseOrder>> SearchAsync(
        PagedQuery query, PurchaseOrderFilter filter, CancellationToken ct = default);

    /// <summary>Đơn kèm các dòng hàng; null khi không có.</summary>
    Task<PurchaseOrder?> GetByIdAsync(int id, CancellationToken ct = default);

    /// <summary>Đọc đơn và giữ khóa ghi tới hết transaction (QĐ-03).</summary>
    Task<PurchaseOrder?> GetForUpdateAsync(int id, CancellationToken ct = default);

    Task<PurchaseOrder?> GetByNumberAsync(string poNumber, CancellationToken ct = default);

    /// <summary>Cấp số đơn theo tháng, cùng cách với IR và GI.</summary>
    Task<string> NextPoNumberAsync(DateTime now, CancellationToken ct = default);

    Task<int> InsertAsync(PurchaseOrder order, CancellationToken ct = default);

    /// <summary>
    /// Cập nhật phần đầu đơn kèm kiểm tra RowVersion. Trả 0 khi ai đó đã sửa
    /// trước — người gọi trả 409 thay vì ghi đè.
    /// </summary>
    Task<int> UpdateAsync(PurchaseOrder order, byte[] rowVersion, CancellationToken ct = default);

    /// <summary>
    /// Đổi trạng thái kèm điều kiện trạng thái cũ. Trả 0 khi trạng thái đã đổi
    /// — hai lệnh cùng lúc chỉ một lệnh thắng.
    /// </summary>
    Task<int> ChangeStatusAsync(
        int purchaseOrderId, string fromStatus, string toStatus, DateTime now,
        string? cancelReason, CancellationToken ct = default);

    Task DeleteDetailsAsync(int purchaseOrderId, CancellationToken ct = default);

    Task<int> InsertDetailAsync(PurchaseOrderDetail detail, CancellationToken ct = default);

    // ------------------------------------------------------------- kiện --

    // -------------------------------------------------------- lần quét --

    // ------------------------------------------------------- phiếu nhận --

    Task SetPackageCountAsync(int detailId, int count, CancellationToken ct = default);

    /// <summary>Trạng thái do kho báo. 0 dòng nghĩa là event cũ hơn bản đang giữ.</summary>
    Task<int> ApplyReceivedAsync(int id, string status, DateTime at, long version, CancellationToken ct = default);

    Task SetLineReceivedAsync(int orderId, PurchaseOrderLineReceived line, CancellationToken ct = default);

    Task RejectCancellationAsync(int id, string? because, CancellationToken ct = default);
}
