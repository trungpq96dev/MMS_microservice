namespace MMS.Warehouse.Features.Receiving;

public sealed record GoodsReceiptLineDto(
    int PurchaseOrderDetailId,
    string MaterialCode,
    string MaterialName,
    string LotNumber,
    decimal Quantity,
    decimal UnitCost,
    decimal LineAmount);

public sealed record GoodsReceiptDto(
    int Id,
    string ReceiptNumber,
    int PurchaseOrderId,
    string PONumber,
    string WarehouseCode,
    string? BinCode,
    DateOnly ReceiptDate,
    DateTime ReceivedAt,
    string ReceivedByFullName,
    decimal TotalQuantity,
    decimal TotalAmount,
    string? Notes,
    IReadOnlyList<GoodsReceiptLineDto> Lines);

public sealed record GoodsReceiptKpiDto(
    int ReceiptCount,
    decimal TotalQuantity,
    decimal TotalAmount,
    int PendingPoCount);

public sealed record GoodsReceiptListItemDto(
    int Id,
    string ReceiptNumber,
    int PurchaseOrderId,
    string PONumber,
    string SupplierName,
    string? SupplierCode,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    string? BinCode,
    DateOnly ReceiptDate,
    DateTime ReceivedAt,
    string ReceivedByFullName,
    decimal TotalQuantity,
    decimal TotalAmount,
    string? Notes,
    int LineCount,
    int PackageCount);

public sealed record GoodsReceiptSearchResultDto(
    GoodsReceiptKpiDto Kpi,
    PagedResult<GoodsReceiptListItemDto> Receipts);

/// <summary>
/// Bộ lọc danh sách phiếu nhận hàng. Mỗi cột text một thuộc tính riêng thay cho
/// một ô tìm kiếm gộp: ô gộp phải OR qua mọi cột nên quét toàn bảng, còn lọc
/// theo cột thì các điều kiện AND với nhau và chỉ chạm đúng cột đang lọc.
/// </summary>
public sealed class GoodsReceiptFilter
{
    public int? WarehouseId { get; set; }
    public int? SupplierId { get; set; }
    public DateTime? FromUtc { get; set; }
    public DateTime? ToUtc { get; set; }

    public string? Receipt { get; set; }
    public string? PoNumber { get; set; }
    public string? Supplier { get; set; }
    public string? ReceivedBy { get; set; }
}

public sealed record GoodsReceiptDetailLineDto(
    int Id,
    int PurchaseOrderDetailId,
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    int LotId,
    string LotNumber,
    decimal Quantity,
    decimal UnitCost,
    decimal LineAmount,
    decimal OrderedQuantity,
    decimal CumulativeReceivedQuantity);

public sealed record GoodsReceiptScanItemDto(
    int Id,
    string ScanType,
    string? PackageNumber,
    string MaterialCode,
    string MaterialName,
    decimal Quantity,
    string ScannedByFullName,
    DateTime CreatedAt);

public sealed record GoodsReceiptDetailDto(
    int Id,
    string ReceiptNumber,
    int PurchaseOrderId,
    string PONumber,
    string SupplierName,
    string? SupplierCode,
    string? SupplierEmail,
    DateOnly OrderDate,
    DateOnly? ExpectedDate,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    string? BinCode,
    DateOnly ReceiptDate,
    DateTime ReceivedAt,
    string ReceivedByFullName,
    decimal TotalQuantity,
    decimal TotalAmount,
    string? Notes,
    IReadOnlyList<GoodsReceiptDetailLineDto> Lines,
    IReadOnlyList<GoodsReceiptScanItemDto> Scans);
