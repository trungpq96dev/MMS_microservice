namespace MMS.BuildingBlocks;

/// <summary>
/// Mã lỗi nghiệp vụ trả về trong ProblemDetails.code (QĐ-05).
/// Frontend map mã này sang thông báo tiếng Việt, không parse message.
/// </summary>
public static class ErrorCodes
{
    // --- Chung ---
    public const string ValidationFailed   = "VALIDATION_FAILED";
    public const string NotFound           = "NOT_FOUND";
    public const string Forbidden          = "FORBIDDEN";
    public const string Unauthorized       = "UNAUTHORIZED";
    public const string Conflict           = "CONFLICT";
    public const string ConcurrencyConflict = "CONCURRENCY_CONFLICT";
    public const string InternalError      = "INTERNAL_ERROR";

    // --- Auth ---
    public const string InvalidCredentials = "INVALID_CREDENTIALS";
    public const string UserInactive       = "USER_INACTIVE";
    public const string RefreshTokenInvalid = "REFRESH_TOKEN_INVALID";
    public const string RefreshTokenExpired = "REFRESH_TOKEN_EXPIRED";

    // --- Master data ---
    public const string DuplicateCode      = "DUPLICATE_CODE";
    public const string ReferencedByOthers = "REFERENCED_BY_OTHERS";
    public const string InvalidPackingSize = "INVALID_PACKING_SIZE";

    // --- Budget (spec 4) ---
    public const string BudgetInsufficient   = "BUDGET_INSUFFICIENT";
    public const string BudgetNotConfigured  = "BUDGET_NOT_CONFIGURED";
    public const string BudgetPeriodClosed   = "BUDGET_PERIOD_CLOSED";
    public const string BudgetAlreadyReserved = "BUDGET_ALREADY_RESERVED";
    public const string BudgetAlreadyRefunded = "BUDGET_ALREADY_REFUNDED";

    // --- Issue Request (spec 5) ---
    public const string RequestNotEditable    = "REQUEST_NOT_EDITABLE";
    public const string InvalidStatusTransition = "INVALID_STATUS_TRANSITION";
    public const string RequestAlreadyDecided = "REQUEST_ALREADY_DECIDED";
    public const string RequestEmpty          = "REQUEST_EMPTY";
    public const string ReasonRequired        = "REASON_REQUIRED";
    public const string WarehouseMismatch     = "WAREHOUSE_MISMATCH";
    public const string MaterialInactive      = "MATERIAL_INACTIVE";
    public const string MaterialRoutingMismatch = "MATERIAL_ROUTING_MISMATCH";
    public const string NotRequestOwner       = "NOT_REQUEST_OWNER";
    public const string DepartmentMismatch    = "DEPARTMENT_MISMATCH";

    // --- Email notification (spec 14) ---
    public const string EmailAlreadySent      = "EMAIL_ALREADY_SENT";

    // --- Picking & kho (spec 6.3, 7.4, 10.3) ---
    public const string RequestNotPickable    = "REQUEST_NOT_PICKABLE";
    public const string PickingAlreadyClaimed = "PICKING_ALREADY_CLAIMED";
    public const string NotClaimOwner         = "NOT_CLAIM_OWNER";
    public const string ClaimExpired          = "CLAIM_EXPIRED";
    public const string NoActiveClaim         = "NO_ACTIVE_CLAIM";
    public const string PackageNotFound       = "PACKAGE_NOT_FOUND";
    public const string PackageAlreadyScanned = "PACKAGE_ALREADY_SCANNED";
    public const string PackageNotAvailable   = "PACKAGE_NOT_AVAILABLE";
    public const string PackageWrongMaterial  = "PACKAGE_WRONG_MATERIAL";
    public const string PackageWrongWarehouse = "PACKAGE_WRONG_WAREHOUSE";
    public const string MaterialNotInRequest  = "MATERIAL_NOT_IN_REQUEST";
    public const string ExceedsRequested      = "EXCEEDS_REQUESTED";
    public const string InsufficientStock     = "INSUFFICIENT_STOCK";
    public const string NothingPicked         = "NOTHING_PICKED";
    public const string PickingIncomplete     = "PICKING_INCOMPLETE";
    public const string AlreadyIssued         = "ALREADY_ISSUED";
    public const string ScanAlreadyVoided     = "SCAN_ALREADY_VOIDED";
    public const string FifoViolation         = "FIFO_VIOLATION";

    /// <summary>
    /// Nhập lẻ nhiều hơn một kiện cho vật tư bắt buộc chia kiện. Phần dư sau khi
    /// chia kiện luôn nhỏ hơn một kiện, nên con số lớn hơn thế nghĩa là đang lấy
    /// hàng của một kiện mà không quét nó.
    /// </summary>
    public const string LooseExceedsPackSize  = "LOOSE_EXCEEDS_PACK_SIZE";

    /// <summary>Nhập lẻ cho vật tư chia kiện mà không nói đang bóc kiện nào.</summary>
    public const string OpenedPackageRequired = "OPENED_PACKAGE_REQUIRED";

    // --- Phase 4: đơn mua hàng và nhận hàng ---
    public const string PoNotEditable        = "PO_NOT_EDITABLE";
    public const string PoNotReceivable      = "PO_NOT_RECEIVABLE";
    public const string PoNotCancellable     = "PO_NOT_CANCELLABLE";
    public const string PoNoLines            = "PO_NO_LINES";
    public const string PoDuplicateMaterial  = "PO_DUPLICATE_MATERIAL";
    public const string PackageNotExpected   = "PACKAGE_NOT_EXPECTED";
    public const string PackageWrongPo       = "PACKAGE_WRONG_PO";
    public const string PackageAlreadyReceived = "PACKAGE_ALREADY_RECEIVED";
    public const string ExceedsOrdered       = "EXCEEDS_ORDERED";
    public const string NothingReceived      = "NOTHING_RECEIVED";
    public const string LooseNotAllowed      = "LOOSE_NOT_ALLOWED";

    // --- Phase 5: chuyển kho ---
    public const string TransferNotEditable     = "TRANSFER_NOT_EDITABLE";
    public const string TransferNotDispatchable = "TRANSFER_NOT_DISPATCHABLE";
    public const string TransferNotReceivable   = "TRANSFER_NOT_RECEIVABLE";
    public const string TransferNotCancellable  = "TRANSFER_NOT_CANCELLABLE";
    public const string TransferNoLines         = "TRANSFER_NO_LINES";
    public const string TransferDuplicateMaterial = "TRANSFER_DUPLICATE_MATERIAL";
    public const string TransferSameWarehouse   = "TRANSFER_SAME_WAREHOUSE";
    public const string PackageNotInTransit     = "PACKAGE_NOT_IN_TRANSIT";
    public const string PackageWrongTransfer    = "PACKAGE_WRONG_TRANSFER";
    public const string ExceedsDispatched       = "EXCEEDS_DISPATCHED";
    public const string TransferIncomplete      = "TRANSFER_INCOMPLETE";

    // --- Phase 6: đối chiếu SAP ---

    /// <summary>File không phải .xlsx, .csv hay .txt.</summary>
    public const string SapUnsupportedFormat = "SAP_UNSUPPORTED_FORMAT";

    /// <summary>Thiếu cột bắt buộc, hoặc tên cột không khớp mẫu.</summary>
    public const string SapInvalidHeader = "SAP_INVALID_HEADER";

    /// <summary>File rỗng, hoặc không dòng dữ liệu nào đọc được.</summary>
    public const string SapEmptyFile = "SAP_EMPTY_FILE";

    /// <summary>Mọi dòng đều hỏng: lô nạp bị từ chối nguyên vẹn.</summary>
    public const string SapAllRowsInvalid = "SAP_ALL_ROWS_INVALID";

    /// <summary>Lô nạp đã bị từ chối thì không chạy đối chiếu được.</summary>
    public const string SapBatchRejected = "SAP_BATCH_REJECTED";

    /// <summary>Chưa chạy đối chiếu lượt nào.</summary>
    public const string SapNotReconciled = "SAP_NOT_RECONCILED";

    /// <summary>Kỳ kế toán đã đóng: không nạp, không điều chỉnh, không ghi giao dịch.</summary>
    public const string PeriodClosed = "PERIOD_CLOSED";

    /// <summary>Còn dòng lệch vượt ngưỡng chưa xử lý, chưa đóng kỳ được (OQ-09).</summary>
    public const string PeriodNotReadyToClose = "PERIOD_NOT_READY_TO_CLOSE";

    /// <summary>Không tìm thấy kỳ kế toán cho ngày/mã đã cho.</summary>
    public const string PeriodNotFound = "PERIOD_NOT_FOUND";

    /// <summary>Kỳ kế toán đang mở, không cần mở lại.</summary>
    public const string PeriodAlreadyOpen = "PERIOD_ALREADY_OPEN";

    // --- Idempotency ---
    public const string IdempotencyKeyReused = "IDEMPOTENCY_KEY_REUSED";
}
