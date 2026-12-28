namespace MMS.BuildingBlocks;

/// <summary>
/// Mã lỗi chung cho mọi service, trả về trong ProblemDetails.code (QĐ-05).
/// Mã lỗi của một nghiệp vụ nằm ở service sở hữu nó, ví dụ WarehouseErrors.
/// Frontend map theo mã, không đọc message.
/// </summary>
public static class ErrorCodes
{
    public const string ValidationFailed        = "VALIDATION_FAILED";
    public const string NotFound                = "NOT_FOUND";
    public const string Forbidden               = "FORBIDDEN";
    public const string Unauthorized            = "UNAUTHORIZED";
    public const string Conflict                = "CONFLICT";
    public const string ConcurrencyConflict     = "CONCURRENCY_CONFLICT";
    public const string InternalError           = "INTERNAL_ERROR";
    public const string DuplicateCode           = "DUPLICATE_CODE";
    public const string InvalidStatusTransition = "INVALID_STATUS_TRANSITION";
    public const string ReasonRequired          = "REASON_REQUIRED";
}
