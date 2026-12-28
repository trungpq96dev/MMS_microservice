namespace MMS.Warehouse.Features.Quality;

public sealed record IqcInspectionDto(
    int Id,
    string InspectionNumber,
    int? InboundRequestId,
    int? PurchaseOrderId,
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    int? LotId,
    int? PackageId,
    string? PackageNumber,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    decimal InspectedQty,
    decimal PassedQty,
    decimal RejectedQty,
    decimal ScrapQty,
    string Status,
    string? DefectReason,
    string? InspectorFullName,
    DateTime? InspectedAt,
    string? Notes,
    DateTime CreatedAt);

public sealed record CreateIqcRequest(
    int WarehouseId,
    int MaterialId,
    decimal InspectedQty,
    int? InboundRequestId = null,
    int? PurchaseOrderId = null,
    int? LotId = null,
    int? PackageId = null,
    string? Notes = null);

public sealed record CompleteIqcRequest(
    decimal PassedQty,
    decimal RejectedQty,
    decimal ScrapQty,
    string? DefectReason = null,
    string? Notes = null);

public sealed record PutAwayTaskDto(
    int Id,
    string TaskNumber,
    int? IqcInspectionId,
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    int? LotId,
    int? PackageId,
    string? PackageNumber,
    int WarehouseId,
    string WarehouseCode,
    int? FromBinId,
    string? FromBinCode,
    int? ToBinId,
    string? ToBinCode,
    decimal PlannedQty,
    decimal MovedQty,
    string Status,
    string? CompletedByFullName,
    DateTime? CompletedAt,
    string? Notes,
    DateTime CreatedAt);

public sealed record CompletePutAwayRequest(
    int ToBinId,
    decimal MovedQty,
    Guid? ScanId = null,
    string? Notes = null);
