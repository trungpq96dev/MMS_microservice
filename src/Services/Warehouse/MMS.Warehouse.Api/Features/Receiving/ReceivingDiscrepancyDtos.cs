namespace MMS.Warehouse.Features.Receiving;

/// <summary>Ghi nhận sai lệch / hàng hỏng khi nhận hàng (PO, Inbound Request).</summary>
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
