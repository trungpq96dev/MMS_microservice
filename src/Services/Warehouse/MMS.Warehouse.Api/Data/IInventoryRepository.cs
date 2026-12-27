namespace MMS.Warehousing;

public interface IInventoryRepository
{
    Task<PagedResult<InventoryBalance>> SearchBalancesAsync(
        PagedQuery query, int? materialId, int? warehouseId, bool belowMinOnly, CancellationToken ct = default);

    Task<InventoryBalance?> GetBalanceAsync(int materialId, int warehouseId, CancellationToken ct = default);

    Task<IReadOnlyList<InventoryLot>> GetLotsAsync(
        int materialId, int warehouseId, bool onlyAvailable, CancellationToken ct = default);

    /// <summary>
    /// Tồn theo lô, đã khóa ghi tới hết transaction (QĐ-03).
    ///
    /// Phải khóa trước khi tính phân bổ: nếu đọc tồn rồi mới khóa, hai phiếu
    /// xuất cùng lúc đều thấy lô còn hàng và cùng quyết định lấy từ đó.
    /// </summary>
    Task<IReadOnlyList<LotStock>> GetLotStockForUpdateAsync(
        int materialId, int warehouseId, CancellationToken ct = default);

    Task<InventoryLot?> GetLotByIdAsync(int lotId, CancellationToken ct = default);

    /// <summary>Trừ tồn của một lô. Trả về số dòng đổi; 0 nghĩa là tồn không đủ.</summary>
    Task<int> ConsumeLotAsync(int lotId, decimal quantity, CancellationToken ct = default);

    /// <summary>Trừ tồn tổng của cặp (vật tư, kho) và trả về số dư sau khi trừ.</summary>
    Task<decimal> ConsumeBalanceAsync(
        int materialId, int warehouseId, decimal quantity, CancellationToken ct = default);

    /// <summary>Tạo lô mới khi nhận hàng. Trả về Id của lô.</summary>
    Task<int> InsertLotAsync(InventoryLot lot, CancellationToken ct = default);

    /// <summary>
    /// Cộng tồn tổng của cặp (vật tư, kho) và cập nhật giá bình quân di động
    /// (OQ-11). Tạo dòng số dư nếu chưa có. Trả về tồn sau khi cộng.
    /// </summary>
    Task<decimal> AddBalanceAsync(
        int materialId, int warehouseId, decimal quantity, decimal unitCost,
        CancellationToken ct = default);

    /// <summary>
    /// Cộng (hoặc trừ, khi âm) phần đang trên đường của cặp (vật tư, kho).
    /// Trả 0 khi trừ nhiều hơn số đang có — CHECK của bảng cấm số âm, nên điều
    /// kiện nằm luôn trong WHERE để lệnh không nổ mà trả về 0 cho người gọi.
    /// </summary>
    Task<int> AddInTransitAsync(
        int materialId, int warehouseId, decimal delta, CancellationToken ct = default);

    Task<long> InsertLedgerAsync(InventoryLedgerEntry entry, CancellationToken ct = default);

    Task<PagedResult<InventoryLedgerEntry>> SearchLedgerAsync(
        PagedQuery query, int? materialId, int? warehouseId, string? transactionType,
        CancellationToken ct = default);

    /// <summary>
    /// Đối chiếu số dư với sổ cái (spec 10.3). Mọi dòng phải khớp; lệch là dấu
    /// hiệu có đường ghi nào đó không đi qua sổ cái.
    /// </summary>
    Task<IReadOnlyList<InventoryReconciliationRow>> ReconcileAsync(
        int? warehouseId, CancellationToken ct = default);

    /// <summary>
    /// Tồn theo bin (spec 10.1): gộp lô theo vị trí lưu để người trong kho biết
    /// phải đi tới đâu, thay vì chỉ biết kho nào có hàng.
    /// </summary>
    Task<IReadOnlyList<BinStockRow>> GetStockByBinAsync(
        int? warehouseId, int? materialId, CancellationToken ct = default);

    /// <summary>Dữ liệu tổng hợp cho màn hình Stock nhập kho trong 1 SP multi-resultset.</summary>
    /// <summary>Dữ liệu tổng hợp cho màn hình Stock xuất kho trong 1 SP multi-resultset.</summary>
    Task<OutboundStockSnapshot> GetOutboundStockAsync(
        PagedQuery query, StockMovementFilter filter, CancellationToken ct = default);

    /// <summary>Dữ liệu thô cho ma trận xuất kho &amp; tồn cuối ngày theo kỳ.</summary>
    Task<OutboundDailyMatrixSnapshot> GetOutboundDailyMatrixAsync(
        DateTime fromUtc, DateTime toUtc, int tzOffsetMinutes,
        int? warehouseId, string? transactionType, string? material,
        CancellationToken ct = default);

    /// <summary>Dữ liệu thô cho ma trận nhập kho &amp; tồn cuối ngày theo kỳ.</summary>
    Task<InboundDailyMatrixSnapshot> GetInboundDailyMatrixAsync(
        DateTime fromUtc, DateTime toUtc, int tzOffsetMinutes,
        int? warehouseId, string? transactionType, string? material,
        CancellationToken ct = default);

    /// <summary>Dữ liệu thô cho đối soát tồn kho đầu kỳ / In-Out theo ngày / cuối kỳ.</summary>
    Task<InventoryDailyReconSnapshot> GetDailyReconciliationAsync(
        DateTime fromUtc, DateTime toUtc, int tzOffsetMinutes,
        int? warehouseId, string? material,
        CancellationToken ct = default);
}

public sealed record InboundStockSnapshot(
    StockMovementKpiDto Kpi,
    IReadOnlyList<StockMovementSummaryRowDto> Summaries,
    PagedResult<InventoryLedgerEntry> Ledger,
    IReadOnlyList<InboundReceiptRowDto> RecentReceipts,
    IReadOnlyList<ExpectedPackageRowDto> ExpectedPackages);

public sealed record OutboundStockSnapshot(
    StockMovementKpiDto Kpi,
    IReadOnlyList<StockMovementSummaryRowDto> Summaries,
    PagedResult<InventoryLedgerEntry> Ledger,
    IReadOnlyList<OutboundIssueRowDto> RecentIssues);

public sealed record OutboundDailyBaseRow(
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    decimal MinStock,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    decimal CurrentStock,
    decimal OpeningStock);

public sealed record OutboundDailyMoveRow(
    int MaterialId,
    int WarehouseId,
    DateTime LocalDate,
    decimal DayIn,
    decimal DayAllOut,
    decimal DayOut,
    int HasNonSeedActivity);

public sealed record OutboundDailyMatrixSnapshot(
    IReadOnlyList<OutboundDailyBaseRow> Rows,
    IReadOnlyList<OutboundDailyMoveRow> Movements);

public sealed record InboundDailyMoveRow(
    int MaterialId,
    int WarehouseId,
    DateTime LocalDate,
    decimal DayAllIn,
    decimal DayAllOut,
    decimal DayIn,
    int HasNonSeedActivity);

public sealed record InboundDailyMatrixSnapshot(
    IReadOnlyList<OutboundDailyBaseRow> Rows,
    IReadOnlyList<InboundDailyMoveRow> Movements);

public sealed record InventoryDailyReconMoveRow(
    int MaterialId,
    int WarehouseId,
    DateTime LocalDate,
    decimal DayIn,
    decimal DayOut);

public sealed record InventoryDailyReconSnapshot(
    IReadOnlyList<OutboundDailyBaseRow> Rows,
    IReadOnlyList<InventoryDailyReconMoveRow> Movements);

public sealed class BinStockRow
{
    public int      WarehouseId { get; set; }
    public string   WarehouseCode { get; set; } = string.Empty;
    public int?     BinId { get; set; }
    public string?  BinCode { get; set; }
    public string?  BinName { get; set; }
    public int      MaterialId { get; set; }
    public string   MaterialCode { get; set; } = string.Empty;
    public string   MaterialName { get; set; } = string.Empty;
    public string   UomCode { get; set; } = string.Empty;
    public decimal  OnHandQuantity { get; set; }
    public decimal  AvailableQuantity { get; set; }
    public int      LotCount { get; set; }
    public int      PackageCount { get; set; }
    public DateOnly? OldestReceiptDate { get; set; }
}

public sealed class InventoryReconciliationRow
{
    public int     MaterialId { get; set; }
    public string  MaterialCode { get; set; } = string.Empty;
    public int     WarehouseId { get; set; }
    public string  WarehouseCode { get; set; } = string.Empty;

    public decimal BalanceOnHand { get; set; }
    public decimal LedgerOnHand { get; set; }
    public decimal LotOnHand { get; set; }

    /// <summary>Tổng số lượng nằm trong các kiện còn ở trạng thái sẵn sàng.</summary>
    public decimal PackageOnHand { get; set; }

    /// <summary>
    /// Số lô mà tổng các kiện sẵn sàng lớn hơn tồn của chính lô đó — nghĩa là có
    /// kiện rỗng: hàng đã ra khỏi lô nhưng kiện vẫn mang trạng thái sẵn sàng.
    /// </summary>
    public int ExcessPackageLots { get; set; }

    /// <summary>
    /// Kiện ít hơn tồn là bình thường (phần hàng lẻ không đóng kiện), nhiều hơn
    /// thì không: đó là hàng đã đi mất mà kiện còn đứng lại.
    /// </summary>
    public bool IsMatched =>
        BalanceOnHand == LedgerOnHand && BalanceOnHand == LotOnHand && ExcessPackageLots == 0;
}
