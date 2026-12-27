namespace MMS.Warehousing;

public interface IPickingRepository
{
    // ------------------------------------------------------------ phiên --

    /// <summary>
    /// Tạo phiên mới. Ném <see cref="DuplicateClaimException"/> khi yêu cầu đã
    /// có phiên chưa thả — chỉ mục duy nhất ở database quyết định, không phải
    /// một lần SELECT trước đó (QĐ-03).
    /// </summary>
    Task<int> InsertSessionAsync(PickingSession session, CancellationToken ct = default);

    Task<PickingSession?> GetActiveSessionAsync(int issueRequestId, CancellationToken ct = default);

    /// <summary>Đọc phiên và giữ khóa ghi tới hết transaction.</summary>
    /// <summary>
    /// Phiên đang mở, hoặc phiên gần nhất nếu không còn phiên nào mở.
    ///
    /// Màn hình cần biết "ai vừa thả yêu cầu này và vì sao" chứ không chỉ "hiện
    /// có ai đang giữ không" — người nhận tiếp theo đọc đúng dòng đó.
    /// </summary>
    Task<PickingSession?> GetLatestSessionAsync(int issueRequestId, CancellationToken ct = default);

    Task<PickingSession?> GetSessionForUpdateAsync(int sessionId, CancellationToken ct = default);

    Task<PickingSession?> GetSessionByIdAsync(int sessionId, CancellationToken ct = default);

    /// <summary>
    /// Thả phiên kèm điều kiện phiên còn hiệu lực. Trả 0 khi có người thả trước
    /// — hai lệnh thả cùng lúc chỉ một lệnh thắng, và lý do thả không bị ghi đè.
    /// </summary>
    Task<int> ReleaseSessionAsync(
        int sessionId, string releaseType, int? releasedByUserId, string? reason,
        DateTime releasedAt, CancellationToken ct = default);

    /// <summary>Đẩy hạn sử dụng của phiên ra xa sau mỗi lần quét (OQ-06).</summary>
    Task<int> TouchSessionAsync(int sessionId, DateTime lastScanAt, DateTime expiresAt, CancellationToken ct = default);

    /// <summary>Các phiên đã quá hạn, để job nền thu hồi.</summary>
    Task<IReadOnlyList<PickingSession>> GetExpiredSessionsAsync(
        DateTime asOf, int limit, CancellationToken ct = default);

    // ------------------------------------------------------------- quét --

    Task<int> InsertScanAsync(PickingScan scan, CancellationToken ct = default);

    Task<PickingScan?> GetScanByScanIdAsync(Guid scanId, CancellationToken ct = default);

    Task<PickingScan?> GetScanByIdAsync(int id, CancellationToken ct = default);

    /// <summary>Các lần quét còn hiệu lực của một yêu cầu, cũ trước.</summary>
    Task<IReadOnlyList<PickingScan>> GetScansAsync(
        int issueRequestId, bool includeVoided, CancellationToken ct = default);

    Task<int> VoidScanAsync(
        int scanId, int voidedByUserId, string reason, DateTime voidedAt, CancellationToken ct = default);

    /// <summary>Kiện đã được quét ở đâu đó và chưa hủy?</summary>
    Task<PickingScan?> GetActiveScanForPackageAsync(int packageId, CancellationToken ct = default);

    /// <summary>
    /// Mọi lần quét còn hiệu lực trên một kiện, kể cả của yêu cầu khác. Dùng để
    /// biết một kiện đã bị bóc mất bao nhiêu trước khi cho bóc tiếp.
    /// </summary>
    Task<IReadOnlyList<PickingScan>> GetActiveScansForPackageAsync(
        int packageId, CancellationToken ct = default);

    // ------------------------------------------------------ phiếu xuất --

    Task<string> NextTransactionNumberAsync(DateTime now, CancellationToken ct = default);

    Task<int> InsertTransactionAsync(IssueTransaction transaction, CancellationToken ct = default);

    /// <summary>
    /// Ghi lại tổng của phiếu sau khi đã duyệt hết các dòng.
    ///
    /// Phiếu được chèn trước với tổng bằng 0 vì sổ cái kho cần Id của nó để
    /// tham chiếu; tổng chỉ biết được sau khi phân bổ xong từng lô.
    /// </summary>
    Task<int> UpdateTransactionTotalsAsync(
        int transactionId, decimal totalQuantity, decimal totalAmount, CancellationToken ct = default);

    Task<int> InsertTransactionLineAsync(IssueTransactionLine line, CancellationToken ct = default);

    Task<IssueTransaction?> GetTransactionByRequestAsync(int issueRequestId, CancellationToken ct = default);

    /// <summary>Cộng dồn số đã xuất vào dòng yêu cầu.</summary>
    Task<int> AddIssuedQuantityAsync(
        int issueRequestDetailId, decimal quantity, CancellationToken ct = default);

    /// <summary>
    /// Ghi lý do thiếu hàng cho một dòng yêu cầu; null = bỏ chọn lý do.
    /// </summary>
    Task<int> SetLineShortageReasonAsync(
        int issueRequestDetailId, int? shortageReasonId, CancellationToken ct = default);

    /// <summary>
    /// Đọc toàn bộ dữ liệu dựng màn hình PickingBoard (Session, Scans, Transaction,
    /// LineMetrics tính sẵn tồn khả dụng &amp; lô FIFO kế tiếp) trong 1 round-trip SP.
    /// </summary>
    Task<PickingBoardData> GetBoardDataAsync(int issueRequestId, CancellationToken ct = default);

    /// <summary>
    /// Hàng chờ lấy hàng: phiếu đã GPS duyệt, chưa xuất xong, kèm tiến độ và
    /// phiên đang mở. Một lần gọi cho cả danh sách — hỏi từng phiếu một thì
    /// màn PC phải gọi hàng chục lần chỉ để vẽ một bảng.
    /// </summary>
    Task<IReadOnlyList<PickingQueueItem>> GetQueueAsync(int top, CancellationToken ct = default);

    /// <summary>Danh sách phẳng các dòng vật tư (mode: Pending hoặc Issued) cho màn Picking (PC).</summary>
    Task<IReadOnlyList<PickingDesktopLineRow>> GetDesktopLinesAsync(string mode, int top, CancellationToken ct = default);
}

/// <summary>Một dòng của hàng chờ lấy hàng (dbo.usp_Picking_GetQueue).</summary>
public sealed record PickingQueueItem(
    int Id,
    string RequestNumber,
    string? RequesterFullName,
    string? DepartmentCode,
    string? DepartmentName,
    string? WarehouseCode,
    DateTime RequestDate,
    string Purpose,
    string FulfillmentStatus,
    int LineCount,
    decimal TotalRequested,
    decimal TotalScanned,
    int ShortLineCount,
    int SettledShortLineCount,
    int? ClaimedByUserId,
    string? ClaimedByFullName,
    DateTime? SessionExpiresAt);

/// <summary>Một dòng phẳng của bảng Picking (PC) (dbo.usp_Picking_GetDesktopLines).</summary>
public sealed record PickingDesktopLineRow(
    int IssueRequestId,
    string RequestNumber,
    string? DepartmentCode,
    string? DepartmentName,
    string? RequesterFullName,
    string? WarehouseCode,
    DateTime RequestDate,
    DateTime PlanIssueDate,
    string FulfillmentStatus,
    int IssueRequestDetailId,
    int LineNumber,
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    bool PackingRequired,
    decimal MasterMaterialSize,
    decimal AvailableStock,
    decimal RequestedQuantity,
    decimal ScannedQuantity,
    int? ShortageReasonId,
    string? ShortageReasonCode,
    string? ShortageReasonName,
    int? ClaimedByUserId,
    string? ClaimedByFullName,
    DateTime? SessionClaimedAt,
    DateTime? SessionExpiresAt,
    DateTime? PickingDateTime,
    string? TransactionNumber);

public sealed record PickingLineMetric(
    int IssueRequestDetailId,
    decimal ScannedQuantity,
    decimal AvailableQuantity,
    string? NextFifoLotNumber,
    // Lý do thiếu đã chọn cho dòng này (master dbo.ShortageReasons).
    int? ShortageReasonId,
    string? ShortageReasonCode,
    string? ShortageReasonName,
    string? ShortageReasonNameVi);

public sealed record PickingBoardData(
    PickingSession? LatestSession,
    IReadOnlyList<PickingScan> Scans,
    IssueTransaction? Transaction,
    IReadOnlyList<PickingLineMetric> LineMetrics);

/// <summary>
/// Hai người cùng claim một yêu cầu (spec 7.3). Hạ tầng ném loại này để tầng
/// service không phải biết mã lỗi 2601/2627 của SQL Server là gì.
/// </summary>
public sealed class DuplicateClaimException : Exception
{
    public DuplicateClaimException(Exception inner)
        : base("This request is already claimed by another user.", inner) { }
}
