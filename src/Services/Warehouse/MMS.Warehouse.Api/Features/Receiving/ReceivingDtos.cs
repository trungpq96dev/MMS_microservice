namespace MMS.Warehouse.Features.Receiving;

// Kiện hàng dùng lại PackageDto của Dtos.Picking: cùng một thứ, chỉ khác lúc
// nhìn — lúc nhận hàng và lúc lấy hàng.

// ----------------------------------------------------------------- đầu vào --

/// <summary>
/// Quét một kiện khi nhận hàng. <paramref name="ScanId"/> do tablet sinh và là
/// khóa chống trùng, giống picking (QĐ-04).
/// </summary>
public sealed record ScanReceivingPackageRequest(
    Guid ScanId,
    string PackageNumber,
    DateTime? ClientScannedAt,
    string? Note);

/// <summary>
/// Nhận số lượng lẻ cho vật tư không bắt buộc chia kiện (spec 9.3).
/// Vật tư có chia kiện thì phải quét kiện, vì kiện đã sinh sẵn từ lúc tạo đơn.
/// </summary>
public sealed record ReceiveLooseRequest(
    Guid ScanId,
    int PurchaseOrderDetailId,
    decimal Quantity,
    DateTime? ClientScannedAt,
    string? Note);

/// <summary>
/// Quét mã vật tư in trên thùng ở cổng nhận hàng (luồng barcode ba bước).
///
/// Không có Quantity: số lượng mỗi lần quét do server quyết theo cấu hình vật
/// tư của chính dòng đơn. Để client gửi lên là mở đường cho một cái máy quét
/// cấu hình sai tự nhận bao nhiêu tùy thích.
/// </summary>
public sealed record ScanPartRequest(
    Guid ScanId,
    string MaterialCode,
    DateTime? ClientScannedAt,
    string? Note);

/// <summary>Chốt những gì đã quét thành một phiếu nhận kho.</summary>
/// <summary>
/// Chốt phiếu nhận. CloseShort = đóng đơn luôn dù chưa nhận đủ: mọi dòng thiếu
/// phải đã chọn lý do từ master Shortage Reasons.
/// </summary>
public sealed record ConfirmReceivingRequest(DateOnly? ReceiptDate, string? Notes, bool CloseShort = false);

/// <summary>Chọn / bỏ chọn lý do nhận thiếu cho một dòng PO. Null = bỏ chọn.</summary>
public sealed record SetReceivingLineShortageReasonRequest(int? ShortageReasonId);

/// <summary>Màn tablet nhận hàng: gõ thẳng số thực nhận cho một dòng.</summary>
public sealed record SetReceivingLineActualQuantityRequest(decimal Quantity);

// ------------------------------------------------------------------ đầu ra --

public sealed record ReceivingScanDto(
    int Id,
    Guid ScanId,
    string ScanType,
    string? PackageNumber,
    int PurchaseOrderDetailId,
    string MaterialCode,
    decimal Quantity,
    bool IsPosted,
    string ScannedByFullName,
    DateTime CreatedAt,
    DateTime? VoidedAt,
    string? VoidReason);

/// <summary>
/// Màn hình nhận hàng trên tablet: đơn đang nhận, tiến độ từng dòng, những gì
/// đã quét nhưng chưa chốt, và các phiếu nhận trước đó.
/// </summary>
public sealed record ReceivingBoardDto(
    int PurchaseOrderId,
    string PONumber,
    string SupplierName,
    string WarehouseCode,
    string? BinCode,
    string Status,
    string StatusLabel,
    bool CanReceive,
    bool CanConfirm,
    // Đóng đơn dù thiếu: mọi dòng hoặc đã đủ, hoặc đã chọn lý do thiếu.
    bool CanCloseShort,
    int ShortLineCount,
    int SettledShortLineCount,
    decimal OrderedQuantity,
    decimal ReceivedQuantity,
    decimal PendingQuantity,
    decimal ProgressPercent,
    IReadOnlyList<ReceivingLineDto> Lines,
    IReadOnlyList<ReceivingScanDto> PendingScans,
    IReadOnlyList<GoodsReceiptDto> Receipts);

public sealed record ReceivingLineDto(
    int PurchaseOrderDetailId,
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    bool PackingRequired,
    decimal MasterMaterialSize,
    decimal OrderedQuantity,
    decimal ReceivedQuantity,
    // Đã quét nhưng chưa chốt vào phiếu nhận nào.
    decimal PendingQuantity,
    decimal RemainingQuantity,
    int ExpectedPackageCount,
    // Lý do nhận thiếu chọn từ master (dbo.ShortageReasons).
    int? ShortageReasonId,
    string? ShortageReasonCode,
    string? ShortageReasonName,
    string? ShortageReasonNameVi,
    // Dòng đã xử lý: nhận đủ (kể cả phần đang chờ chốt), hoặc đã chọn lý do.
    bool IsSettled);

// ------------------------------------ Quản lý danh sách Nhận hàng (Header & Details) --

public sealed record PendingReceivingOrderDto(
    int PurchaseOrderId,
    string PONumber,
    string SupplierName,
    string? SupplierCode,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    DateOnly OrderDate,
    DateOnly? ExpectedDate,
    string Status,
    string StatusLabel,
    decimal TotalAmount,
    decimal OrderedQuantity,
    decimal ReceivedQuantity,
    decimal ProgressPercent,
    int LineCount,
    int ExpectedPackageCount);
