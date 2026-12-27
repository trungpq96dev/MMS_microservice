namespace MMS.Warehousing;

/// <summary>Ghi nhận sai lệch / hàng hỏng khi nhận hàng (PO, Inbound Request, Transfer).</summary>
public sealed record RecordReceivingDiscrepancyRequest(
    int? SourceDetailId,
    int MaterialId,
    int? PackageId,
    decimal ExpectedQuantity,
    decimal AcceptedQuantity,
    decimal RejectedQuantity,
    decimal DamagedQuantity,
    string Reason);

public sealed record ReceivingDiscrepancyDto(
    int Id,
    string SourceType,
    int SourceId,
    string SourceNumber,
    int? SourceDetailId,
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    int WarehouseId,
    string WarehouseCode,
    int? PackageId,
    string? PackageNumber,
    decimal ExpectedQuantity,
    decimal AcceptedQuantity,
    decimal RejectedQuantity,
    decimal DamagedQuantity,
    string Reason,
    int RecordedByUserId,
    string RecordedByFullName,
    string? DeviceId,
    DateTime CreatedAt);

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
