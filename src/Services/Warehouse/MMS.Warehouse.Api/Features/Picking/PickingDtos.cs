namespace MMS.Warehouse.Features.Picking;

// ----------------------------------------------------------------- đầu vào --

/// <summary>Bắt đầu picking bằng cách quét Request QR (spec 7.2 bước 3).</summary>
/// <param name="RequestNumber">Nội dung Request QR, ví dụ IR-202612-0001.</param>
public sealed record ClaimRequest(string RequestNumber);

/// <summary>
/// Quét một kiện. <paramref name="ScanId"/> do tablet sinh và là khóa chống
/// trùng: gửi lại cùng giá trị không tạo giao dịch thứ hai (QĐ-04).
/// </summary>
public sealed record ScanPackageRequest(
    Guid ScanId,
    string PackageNumber,
    DateTime? ClientScannedAt,
    string? Note);

/// <summary>
/// Nhập số lượng lẻ cho một dòng vật tư (spec 7.4).
///
/// PackageNumber là kiện bị mở để lấy phần lẻ, bắt buộc với vật tư chia kiện:
/// hàng lẻ của loại vật tư đó chỉ có thể đến từ một kiện nào đó bị bóc ra, và
/// kho cần biết kiện nào để lần sau quét nó còn ra đúng số.
/// </summary>
public sealed record LooseQuantityRequest(
    Guid ScanId,
    int IssueRequestDetailId,
    decimal Quantity,
    string? PackageNumber,
    DateTime? ClientScannedAt,
    string? Note);

/// <summary>
/// Quét mã vật tư ở kệ hàng (luồng barcode ba bước).
///
/// Xem ghi chú ở bản sinh đôi bên Receiving: số lượng mỗi lần quét là việc của
/// server, client chỉ nói nó vừa quét trúng mã nào.
/// </summary>
public sealed record ScanPartRequest(
    Guid ScanId,
    string MaterialCode,
    DateTime? ClientScannedAt,
    string? Note);

public sealed record VoidScanRequest(string Reason);

public sealed record ReleaseClaimRequest(string? Reason);

/// <summary>Hoàn tất xuất kho. Đóng thiếu hàng thì bắt buộc có lý do (OQ-12).</summary>
public sealed record CompleteIssueRequest(bool CloseShort, string? Reason);

// ----------------------------------------------------------------- đầu ra --

public sealed record PickingSessionDto(
    int Id,
    int IssueRequestId,
    string RequestNumber,
    int ClaimedByUserId,
    string ClaimedByUserName,
    string ClaimedByFullName,
    DateTime ClaimedAt,
    DateTime ExpiresAt,
    DateTime? LastScanAt,
    DateTime? ReleasedAt,
    string? ReleaseType,
    string? ReleaseTypeLabel,
    string? ReleaseReason,
    bool IsActive,
    bool IsMine);

/// <summary>Tiến độ của một dòng vật tư: đã quét bao nhiêu, còn thiếu bao nhiêu.</summary>
public sealed record PickingLineDto(
    int IssueRequestDetailId,
    int LineNumber,
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    decimal RequestedQuantity,
    decimal ScannedQuantity,
    decimal RemainingQuantity,
    bool PackingRequired,
    bool FifoRequired,
    decimal MasterMaterialSize,
    decimal AvailableStock,
    // NextFifoLotNumber: lô mà FIFO bắt buộc lấy tiếp; null khi vật tư không ép
    // FIFO hoặc kho đã hết tồn.
    string? NextFifoLotNumber,
    bool IsComplete,
    // Lý do thiếu hàng chọn từ master (dbo.ShortageReasons). Dòng lấy thiếu mà
    // đã có lý do thì coi như đã xử lý và cho phép chốt phiếu.
    int? ShortageReasonId,
    string? ShortageReasonCode,
    string? ShortageReasonName,
    string? ShortageReasonNameVi,
    bool IsSettled);

public sealed record PickingScanDto(
    int Id,
    Guid ScanId,
    string ScanType,
    string ScanTypeLabel,
    int IssueRequestDetailId,
    string MaterialCode,
    string MaterialName,
    string? PackageNumber,
    string? LotNumber,
    decimal Quantity,
    string ScannedByFullName,
    DateTime CreatedAt,
    DateTime? ClientScannedAt,
    bool IsVoided,
    string? VoidReason);

/// <summary>Toàn bộ màn hình picking trong một lần gọi: tablet ở kho không nên phải gọi năm endpoint để vẽ một màn hình.</summary>
public sealed record PickingBoardDto(
    int IssueRequestId,
    string RequestNumber,
    string DepartmentName,
    string WarehouseCode,
    string WarehouseName,
    string Purpose,
    string ApprovalStatus,
    string FulfillmentStatus,
    PickingSessionDto? Session,
    IReadOnlyList<PickingLineDto> Lines,
    IReadOnlyList<PickingScanDto> Scans,
    decimal TotalRequested,
    decimal TotalScanned,
    decimal ProgressPercent,
    bool CanComplete,
    // Chốt được dù thiếu: mọi dòng hoặc đã đủ, hoặc đã chọn lý do thiếu.
    bool CanCloseShort,
    int ShortLineCount,
    int SettledShortLineCount,
    // Số tiền dự kiến hoàn lại ngân sách phòng ban khi chốt phiếu ở trạng thái
    // hiện tại (phần chênh lệch của các dòng có tính ngân sách).
    decimal RefundAmount,
    bool HasAnythingPicked,
    IssueTransactionDto? Transaction);

/// <summary>Chọn / bỏ chọn lý do thiếu hàng cho một dòng. Null = bỏ chọn.</summary>
public sealed record SetLineShortageReasonRequest(int? ShortageReasonId);

/// <summary>
/// Màn tablet gõ thẳng số thực đã lấy cho một dòng; backend tự quy ra kiện và
/// hàng lẻ theo FIFO.
/// </summary>
public sealed record SetLineActualQuantityRequest(decimal Quantity);

public sealed record IssueTransactionLineDto(
    int Id,
    int IssueRequestDetailId,
    string MaterialCode,
    string MaterialName,
    string LotNumber,
    DateOnly LotReceiptDate,
    decimal Quantity,
    decimal UnitCost,
    decimal UnitPrice,
    decimal Amount);

public sealed record IssueTransactionDto(
    int Id,
    string TransactionNumber,
    int IssueRequestId,
    string RequestNumber,
    string WarehouseCode,
    string IssuedByFullName,
    DateTime TransactionDate,
    decimal TotalQuantity,
    decimal TotalAmount,
    bool IsShortClosed,
    string? ClosingReason,
    IReadOnlyList<IssueTransactionLineDto> Lines);

public sealed record PackageDto(
    int Id,
    string PackageNumber,
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string WarehouseCode,
    string? BinCode,
    string? LotNumber,
    DateOnly? LotReceiptDate,
    decimal Quantity,
    string Status,
    string StatusLabel);

/// <summary>
/// Một phiếu trong hàng chờ lấy hàng của màn Picking (PC).
///
/// Danh sách phải nói đủ để chọn phiếu mà không phải mở nó: lấy được bao nhiêu
/// rồi, còn mấy dòng thiếu chưa có lý do, và ai đang giữ phiếu.
/// </summary>
/// <summary>Một dòng của bảng phẳng Picking (PC): hiển thị và nhập trực tiếp trên khung view (không có tiền).</summary>
public sealed record PickingDesktopLineDto(
    int IssueRequestId,
    string RequestNumber,
    string? DepartmentCode,
    string? DepartmentName,
    string? RequesterFullName,
    string? WarehouseCode,
    DateTime RequestDate,
    DateOnly PlanIssueDate,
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
    string? TransactionNumber,
    bool IsClaimed,
    bool IsMine,
    bool IsComplete,
    bool IsSettled,
    bool CanEdit,
    bool CanCompleteRequest,
    bool CanCloseShortRequest);

public sealed record PickingQueueItemDto(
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
    decimal ProgressPercent,
    int ShortLineCount,
    int SettledShortLineCount,
    int? ClaimedByUserId,
    string? ClaimedByFullName,
    DateTime? SessionExpiresAt,
    // Phiên đang mở là của chính người đang xem: màn hình mời vào làm tiếp
    // thay vì báo phiếu đang bị người khác giữ.
    bool IsMine);
