namespace MMS.Warehouse.Features.Inventory;

/// <summary>KPI tổng quan của màn hình Stock nhập kho hoặc Stock xuất kho.</summary>
public sealed record StockMovementKpiDto(
    int DocumentCount,
    decimal TotalQuantity,
    decimal TotalAmount,
    int SecondaryPackageCount);

/// <summary>Tổng hợp nhập hoặc xuất gom theo cặp (Vật tư × Kho).</summary>
public sealed record StockMovementSummaryRowDto(
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    decimal PrimaryQuantity,
    decimal TransferQuantity,
    decimal TotalQuantity,
    decimal TotalAmount,
    int MovementCount,
    decimal CurrentOnHand,
    DateTime LastMovementAt);

/// <summary>Một phiếu nhận hàng từ đơn mua (GoodsReceipt).</summary>
public sealed record InboundReceiptRowDto(
    int Id,
    string ReceiptNumber,
    int PurchaseOrderId,
    string PoNumber,
    string SupplierName,
    string WarehouseCode,
    string ReceivedByName,
    DateOnly ReceiptDate,
    DateTime ReceivedAt,
    decimal TotalQuantity,
    decimal TotalAmount,
    int LineCount);

/// <summary>Kiện hàng đã sinh QR theo PO và đang chờ hàng về kho (Status = Expected).</summary>
public sealed record ExpectedPackageRowDto(
    int Id,
    string PackageNumber,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    string WarehouseCode,
    decimal Quantity,
    int? PurchaseOrderId,
    string? PoNumber,
    DateTime CreatedAt);

/// <summary>Một phiếu xuất kho đã hoàn tất (IssueTransaction).</summary>
public sealed record OutboundIssueRowDto(
    int Id,
    string TransactionNumber,
    int IssueRequestId,
    string RequestNumber,
    string DepartmentCode,
    string DepartmentName,
    string WarehouseCode,
    string IssuedByName,
    DateTime TransactionDate,
    decimal TotalQuantity,
    decimal TotalAmount,
    bool IsShortClosed,
    string? ClosingReason,
    int LineCount);

/// <summary>
/// Bộ lọc chung cho Stock nhập kho và Stock xuất kho.
/// Mỗi cột text trên bảng là một thuộc tính riêng thay cho một ô tìm kiếm gộp:
/// ô gộp phải OR qua mọi cột nên quét toàn bảng, còn lọc theo cột thì các điều
/// kiện AND với nhau và chỉ chạm đúng cột đang lọc.
/// </summary>
public sealed class StockMovementFilter
{
    public int? WarehouseId { get; set; }
    public string? TransactionType { get; set; }
    public DateTime? FromUtc { get; set; }
    public DateTime? ToUtc { get; set; }

    // Dùng chung cho cả hai màn: tab tổng hợp và tab nhật ký.
    public string? Material { get; set; }
    public string? Document { get; set; }

    // Riêng màn nhập kho: tab phiếu nhận PO và tab kiện chờ về.
    public string? Receipt { get; set; }
    public string? PoNumber { get; set; }
    public string? Supplier { get; set; }
    public string? Package { get; set; }

    // Riêng màn xuất kho: tab phiếu xuất kho.
    public string? IssueNote { get; set; }
    public string? IssueRequest { get; set; }
    public string? Department { get; set; }
}

/// <summary>Dữ liệu tổng hợp của màn hình Stock nhập kho (/stock/inbound).</summary>
public sealed record InboundStockBoardDto(
    StockMovementKpiDto Kpi,
    IReadOnlyList<StockMovementSummaryRowDto> Summaries,
    PagedResult<InventoryLedgerDto> Ledger,
    IReadOnlyList<InboundReceiptRowDto> RecentReceipts,
    IReadOnlyList<ExpectedPackageRowDto> ExpectedPackages);

/// <summary>Dữ liệu tổng hợp của màn hình Stock xuất kho (/stock/outbound).</summary>
public sealed record OutboundStockBoardDto(
    StockMovementKpiDto Kpi,
    IReadOnlyList<StockMovementSummaryRowDto> Summaries,
    PagedResult<InventoryLedgerDto> Ledger,
    IReadOnlyList<OutboundIssueRowDto> RecentIssues);

/// <summary>Bộ lọc cho ma trận xuất kho &amp; tồn cuối ngày theo kỳ (/stock/outbound).</summary>
public sealed class OutboundDailyMatrixFilter
{
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    /// <summary>Độ lệch phút so với UTC của trình duyệt (ví dụ GMT+7 là +420).</summary>
    public int TzOffsetMinutes { get; set; } = 420;
    public int? WarehouseId { get; set; }
    public string? TransactionType { get; set; }
    public string? Material { get; set; }
}

/// <summary>Giá trị một ngày trên ma trận: lượng xuất trong ngày và tồn còn lại cuối ngày.</summary>
public sealed record OutboundDailyCellDto(
    DateOnly Date,
    decimal OutQuantity,
    decimal RemainingStock);

/// <summary>Một dòng (Vật tư × Kho) trên ma trận xuất kho theo ngày (không có tiền).</summary>
public sealed record OutboundDailyRowDto(
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    decimal MinStock,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    decimal OpeningStock,
    decimal TotalOut,
    decimal CurrentStock,
    IReadOnlyList<OutboundDailyCellDto> Days);

/// <summary>Toàn bộ ma trận xuất kho theo ngày trong kỳ (chỉ gồm các ngày đã có dữ liệu).</summary>
public sealed record OutboundDailyMatrixDto(
    DateOnly FromDate,
    DateOnly ToDate,
    IReadOnlyList<DateOnly> Dates,
    IReadOnlyList<OutboundDailyRowDto> Rows);

/// <summary>Giá trị một ngày trên ma trận nhập kho: lượng nhập trong ngày và tồn còn lại cuối ngày.</summary>
public sealed record InboundDailyCellDto(
    DateOnly Date,
    decimal InQuantity,
    decimal RemainingStock);

/// <summary>Một dòng (Vật tư × Kho) trên ma trận nhập kho theo ngày (không có tiền).</summary>
public sealed record InboundDailyRowDto(
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    decimal MinStock,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    decimal OpeningStock,
    decimal TotalIn,
    decimal CurrentStock,
    IReadOnlyList<InboundDailyCellDto> Days);

/// <summary>Toàn bộ ma trận nhập kho theo ngày trong kỳ.</summary>
public sealed record InboundDailyMatrixDto(
    DateOnly FromDate,
    DateOnly ToDate,
    IReadOnlyList<DateOnly> Dates,
    IReadOnlyList<InboundDailyRowDto> Rows);

/// <summary>Bộ lọc cho bảng đối soát tồn kho đầu kỳ / In-Out theo ngày / cuối kỳ (/inventory).</summary>
public sealed class InventoryDailyReconciliationFilter
{
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    /// <summary>Độ lệch phút so với UTC của trình duyệt (ví dụ GMT+7 là +420).</summary>
    public int TzOffsetMinutes { get; set; } = 420;
    public int? WarehouseId { get; set; }
    public string? Material { get; set; }
}

/// <summary>Biến động nhập / xuất và tồn cuối một ngày.</summary>
public sealed record InventoryDailyReconCellDto(
    DateOnly Date,
    decimal InQuantity,
    decimal OutQuantity,
    decimal EndStock);

/// <summary>Một dòng (Vật tư × Kho): đầu kỳ -> In/Out theo ngày -> Total In / Total Out / Cuối kỳ.</summary>
public sealed record InventoryDailyReconRowDto(
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    decimal MinStock,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    decimal OpeningStock,
    decimal TotalIn,
    decimal TotalOut,
    decimal ClosingStock,
    decimal CurrentStock,
    IReadOnlyList<InventoryDailyReconCellDto> Days);

/// <summary>Toàn bộ ma trận đối soát tồn kho theo ngày trong kỳ.</summary>
public sealed record InventoryDailyReconciliationDto(
    DateOnly FromDate,
    DateOnly ToDate,
    IReadOnlyList<DateOnly> Dates,
    IReadOnlyList<InventoryDailyReconRowDto> Rows);
