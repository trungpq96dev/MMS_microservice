namespace MMS.Warehouse.Features.VendorReturns;

public sealed record VendorReturnListItemDto(
    int Id,
    string ReturnNumber,
    int SupplierId,
    string SupplierCode,
    string SupplierName,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    int? SourceInboundRequestId,
    int? SourceIqcId,
    string Status,
    string Reason,
    decimal TotalQuantity,
    decimal TotalAmount,
    string? Notes,
    string CreatedByFullName,
    string? ApprovedByFullName,
    DateTime? ApprovedAt,
    DateTime? DispatchedAt,
    DateTime? CompletedAt,
    DateTime CreatedAt);

public sealed record VendorReturnLineDto(
    int Id,
    int VendorReturnId,
    int LineNumber,
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    int? LotId,
    int? PackageId,
    string? PackageNumber,
    int? FromBinId,
    string? FromBinCode,
    decimal ReturnQuantity,
    decimal UnitCost,
    decimal LineAmount,
    string? Reason);

public sealed record VendorReturnDetailDto(
    VendorReturnListItemDto Header,
    IReadOnlyList<VendorReturnLineDto> Lines);

public sealed record CreateVendorReturnLineInput(
    int MaterialId,
    decimal ReturnQuantity,
    decimal UnitCost = 0,
    int? LotId = null,
    int? PackageId = null,
    int? FromBinId = null,
    string? Reason = null);

public sealed record CreateVendorReturnInput(
    int SupplierId,
    int WarehouseId,
    string Reason,
    int? SourceInboundRequestId = null,
    int? SourceIqcId = null,
    string? Notes = null,
    IReadOnlyList<CreateVendorReturnLineInput>? Lines = null);
