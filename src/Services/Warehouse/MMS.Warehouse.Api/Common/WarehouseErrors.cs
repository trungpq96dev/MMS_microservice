namespace MMS.Warehouse.Common;

/// <summary>Mã lỗi nghiệp vụ của Warehouse. Mã chung (NOT_FOUND, FORBIDDEN...) nằm ở ErrorCodes trong BuildingBlocks.</summary>
public static class WarehouseErrors
{
    public const string NotRequestOwner        = "NOT_REQUEST_OWNER";
    public const string DepartmentMismatch     = "DEPARTMENT_MISMATCH";
    public const string RequestNotPickable     = "REQUEST_NOT_PICKABLE";
    public const string PickingAlreadyClaimed  = "PICKING_ALREADY_CLAIMED";
    public const string NotClaimOwner          = "NOT_CLAIM_OWNER";
    public const string ClaimExpired           = "CLAIM_EXPIRED";
    public const string NoActiveClaim          = "NO_ACTIVE_CLAIM";
    public const string PackageNotFound        = "PACKAGE_NOT_FOUND";
    public const string PackageAlreadyScanned  = "PACKAGE_ALREADY_SCANNED";
    public const string PackageNotAvailable    = "PACKAGE_NOT_AVAILABLE";
    public const string PackageWrongMaterial   = "PACKAGE_WRONG_MATERIAL";
    public const string PackageWrongWarehouse  = "PACKAGE_WRONG_WAREHOUSE";
    public const string MaterialNotInRequest   = "MATERIAL_NOT_IN_REQUEST";
    public const string ExceedsRequested       = "EXCEEDS_REQUESTED";
    public const string InsufficientStock      = "INSUFFICIENT_STOCK";
    public const string NothingPicked          = "NOTHING_PICKED";
    public const string PickingIncomplete      = "PICKING_INCOMPLETE";
    public const string AlreadyIssued          = "ALREADY_ISSUED";
    public const string ScanAlreadyVoided      = "SCAN_ALREADY_VOIDED";
    public const string FifoViolation          = "FIFO_VIOLATION";

    /// <summary>
    /// Nhập lẻ nhiều hơn một kiện cho vật tư bắt buộc chia kiện. Phần dư sau khi
    /// chia kiện luôn nhỏ hơn một kiện, nên con số lớn hơn thế nghĩa là đang lấy
    /// hàng của một kiện mà không quét nó.
    /// </summary>
    public const string LooseExceedsPackSize   = "LOOSE_EXCEEDS_PACK_SIZE";

    /// <summary>Nhập lẻ cho vật tư chia kiện mà không nói đang bóc kiện nào.</summary>
    public const string OpenedPackageRequired  = "OPENED_PACKAGE_REQUIRED";

    public const string PoNotReceivable        = "PO_NOT_RECEIVABLE";
    public const string PackageNotExpected     = "PACKAGE_NOT_EXPECTED";
    public const string PackageWrongPo         = "PACKAGE_WRONG_PO";
    public const string PackageAlreadyReceived = "PACKAGE_ALREADY_RECEIVED";
    public const string ExceedsOrdered         = "EXCEEDS_ORDERED";
    public const string NothingReceived        = "NOTHING_RECEIVED";
    public const string LooseNotAllowed        = "LOOSE_NOT_ALLOWED";

    /// <summary>File không phải .xlsx, .csv hay .txt.</summary>
    public const string SapUnsupportedFormat   = "SAP_UNSUPPORTED_FORMAT";

    /// <summary>Thiếu cột bắt buộc, hoặc tên cột không khớp mẫu.</summary>
    public const string SapInvalidHeader       = "SAP_INVALID_HEADER";

    /// <summary>File rỗng, hoặc không dòng dữ liệu nào đọc được.</summary>
    public const string SapEmptyFile           = "SAP_EMPTY_FILE";

    /// <summary>Lô nạp đã bị từ chối thì không chạy đối chiếu được.</summary>
    public const string SapBatchRejected       = "SAP_BATCH_REJECTED";

    /// <summary>Chưa chạy đối chiếu lượt nào.</summary>
    public const string SapNotReconciled       = "SAP_NOT_RECONCILED";

    /// <summary>Kỳ kế toán đã đóng: không nạp, không điều chỉnh, không ghi giao dịch.</summary>
    public const string PeriodClosed           = "PERIOD_CLOSED";

    /// <summary>Còn dòng lệch vượt ngưỡng chưa xử lý, chưa đóng kỳ được (OQ-09).</summary>
    public const string PeriodNotReadyToClose  = "PERIOD_NOT_READY_TO_CLOSE";

    /// <summary>Không tìm thấy kỳ kế toán cho ngày/mã đã cho.</summary>
    public const string PeriodNotFound         = "PERIOD_NOT_FOUND";

    /// <summary>Kỳ kế toán đang mở, không cần mở lại.</summary>
    public const string PeriodAlreadyOpen      = "PERIOD_ALREADY_OPEN";
}
