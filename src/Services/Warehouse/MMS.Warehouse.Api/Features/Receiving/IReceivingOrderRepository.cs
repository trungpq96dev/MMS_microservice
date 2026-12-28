namespace MMS.Warehouse.Features.Receiving;

public interface IReceivingOrderRepository
{
    // ------------------------------------------------------- đơn mua hàng --

    /// <summary>Đơn kèm các dòng hàng; null khi không có.</summary>
    Task<ReceivingOrder?> GetByIdAsync(int id, CancellationToken ct = default);

    /// <summary>Đọc đơn và giữ khóa ghi tới hết transaction (QĐ-03).</summary>
    Task<ReceivingOrder?> GetForUpdateAsync(int id, CancellationToken ct = default);

    Task<ReceivingOrder?> GetByNumberAsync(string poNumber, CancellationToken ct = default);

    /// <summary>
    /// Đổi trạng thái kèm điều kiện trạng thái cũ. Trả 0 khi trạng thái đã đổi
    /// — hai lệnh cùng lúc chỉ một lệnh thắng.
    /// </summary>
    Task<int> ChangeStatusAsync(
        int purchaseOrderId, string fromStatus, string toStatus, DateTime now,
        string? cancelReason, CancellationToken ct = default);

    Task<ReceivingOrderLine?> GetDetailForUpdateAsync(int detailId, CancellationToken ct = default);

    /// <summary>
    /// Cộng số đã nhận cho một dòng, kèm điều kiện không vượt số đặt. Trả 0 khi
    /// vượt — spec 9.3 cấm nhận quá, và database là nơi chặn cuối cùng.
    /// </summary>
    Task<int> AddReceivedQuantityAsync(int detailId, decimal quantity, CancellationToken ct = default);

    /// <summary>
    /// Ghi lý do thiếu hàng cho một dòng PO; null = bỏ chọn lý do.
    /// </summary>
    Task<int> SetLineShortageReasonAsync(
        int purchaseOrderDetailId, int? shortageReasonId, CancellationToken ct = default);

    // ------------------------------------------------------------- kiện --

    Task<int> InsertPackageAsync(Package package, CancellationToken ct = default);

    Task<IReadOnlyList<Package>> GetPackagesByOrderAsync(int purchaseOrderId, CancellationToken ct = default);

    /// <summary>Nhận kiện vào kho: gắn lô, đổi trạng thái và ghi thời điểm nhận.</summary>
    Task<int> ReceivePackageAsync(
        int packageId, int lotId, int? binId, DateTime receivedAt, CancellationToken ct = default);

    // -------------------------------------------------------- lần quét --

    Task<ReceivingScan?> GetScanByScanIdAsync(Guid scanId, CancellationToken ct = default);

    Task<ReceivingScan?> GetActiveScanForPackageAsync(int packageId, CancellationToken ct = default);

    Task<int> InsertScanAsync(ReceivingScan scan, CancellationToken ct = default);

    Task<IReadOnlyList<ReceivingScan>> GetScansAsync(
        int purchaseOrderId, bool includeVoided, bool pendingOnly, CancellationToken ct = default);

    Task<int> VoidScanAsync(
        int scanId, int voidedByUserId, string reason, DateTime voidedAt, CancellationToken ct = default);

    /// <summary>Gắn các lần quét đang chờ vào phiếu nhận vừa tạo.</summary>
    /// <summary>
    /// Gắn phiếu nhận cho ĐÚNG những lần quét đã được cộng vào phiếu. Nhận danh
    /// sách Id chứ không phải "mọi lần quét đang chờ": một lần quét lọt vào giữa
    /// lúc đọc và lúc đóng dấu sẽ bị coi là đã nhận mà chưa vào tồn kho.
    /// Trả về số dòng đổi, để người gọi so với số Id đã gửi.
    /// </summary>
    Task<int> PostScansAsync(
        int purchaseOrderId, int goodsReceiptId, IReadOnlyCollection<int> scanIds,
        CancellationToken ct = default);

    // ------------------------------------------------------- phiếu nhận --

    Task<string> NextReceiptNumberAsync(DateTime now, CancellationToken ct = default);

    Task<int> InsertReceiptAsync(GoodsReceipt receipt, CancellationToken ct = default);

    Task<int> InsertReceiptDetailAsync(GoodsReceiptDetail detail, CancellationToken ct = default);

    Task UpdateReceiptTotalsAsync(
        int receiptId, decimal totalQuantity, decimal totalAmount, CancellationToken ct = default);

    Task<IReadOnlyList<GoodsReceipt>> GetReceiptsByOrderAsync(
        int purchaseOrderId, CancellationToken ct = default);

    /// <summary>
    /// Đọc toàn bộ dữ liệu dựng màn hình ReceivingBoard (LineMetrics tính sẵn,
    /// pending scans, receipts &amp; details) trong 1 round-trip SP.
    /// </summary>
    Task<ReceivingBoardData> GetReceivingBoardDataAsync(
        int purchaseOrderId, CancellationToken ct = default);

    /// <summary>Danh sách PO đang chờ kho nhận hàng (Sent / PartiallyReceived).</summary>
    Task<IReadOnlyList<PendingReceivingOrderDto>> GetPendingReceivingOrdersAsync(
        int? warehouseId, CancellationToken ct = default);

    /// <summary>Danh sách phiếu nhận hàng (Header) kèm KPI.</summary>
    Task<GoodsReceiptSearchResultDto> SearchReceiptsAsync(
        PagedQuery query, GoodsReceiptFilter filter, CancellationToken ct = default);

    /// <summary>Chi tiết một phiếu nhận hàng (Header + Details + Scans).</summary>
    Task<GoodsReceiptDetailDto?> GetReceiptDetailAsync(int id, CancellationToken ct = default);
}

public sealed record ReceivingLineMetric(
    int PurchaseOrderDetailId,
    decimal PendingQuantity,
    int ExpectedPackagesRemaining,
    // Lý do thiếu đã chọn cho dòng này (master dbo.ShortageReasons).
    int? ShortageReasonId,
    string? ShortageReasonCode,
    string? ShortageReasonName,
    string? ShortageReasonNameVi);

public sealed record ReceivingBoardData(
    IReadOnlyList<ReceivingLineMetric> LineMetrics,
    IReadOnlyList<ReceivingScan> PendingScans,
    IReadOnlyList<GoodsReceipt> Receipts);
