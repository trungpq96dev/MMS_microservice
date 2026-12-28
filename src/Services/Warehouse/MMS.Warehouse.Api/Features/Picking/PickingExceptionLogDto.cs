namespace MMS.Warehouse.Features.Picking;

public sealed record PickingExceptionLogDto(
    int Id,
    int? IssueRequestId,
    string? RequestNumber,
    string? PackageNumber,
    string ExceptionType,
    string ErrorCode,
    string Message,
    int? UserId,
    string? UserFullName,
    string? DeviceId,
    string? IPAddress,
    DateTime CreatedAt);
