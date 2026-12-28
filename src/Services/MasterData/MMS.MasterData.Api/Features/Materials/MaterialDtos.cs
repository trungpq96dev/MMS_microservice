namespace MMS.MasterData.Features.Materials;

/// <summary>Một dòng trong danh sách vật tư.</summary>
public sealed record MaterialListItemDto(
    int Id,
    string MaterialCode,
    string MaterialName,
    string? CategoryName,
    string? UomCode,
    int? SupplierId,
    string? SupplierCode,
    string? SupplierName,
    string? DefaultWarehouseCode,
    bool BudgetRequired,
    bool PackingRequired,
    decimal MasterMaterialSize,
    bool AllowSizeRounding,
    bool FIFORequired,
    decimal StandardPrice,
    bool IsActive,
    string MaterialRoutingType = "Normal",
    int? DefaultWarehouseId = null,
    int? DestinationWarehouseId = null,
    string? DestinationWarehouseCode = null,
    int? DefaultBinId = null,
    string? DefaultBinCode = null,
    string? DefaultBinName = null,
    DateOnly? ExpiryDate = null);

/// <summary>Chi tiết vật tư, dùng cho màn hình xem/sửa.</summary>
public sealed record MaterialDetailDto(
    int Id,
    string MaterialCode,
    string MaterialName,
    string? Description,
    int CategoryId,
    string? CategoryCode,
    string? CategoryName,
    int UomId,
    string? UomCode,
    string? UomName,
    int? SupplierId,
    string? SupplierCode,
    string? SupplierName,
    int? DefaultWarehouseId,
    string? DefaultWarehouseCode,
    string? DefaultWarehouseName,
    int? DestinationWarehouseId,
    string? DestinationWarehouseCode,
    string? DestinationWarehouseName,
    bool BudgetRequired,
    bool PackingRequired,
    decimal MasterMaterialSize,
    bool AllowSizeRounding,
    bool FIFORequired,
    decimal StandardPrice,
    decimal? MinStockLevel,
    bool IsActive,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    string RowVersion,
    string MaterialRoutingType = "Normal",
    int? DefaultBinId = null,
    string? DefaultBinCode = null,
    string? DefaultBinName = null,
    DateOnly? ExpiryDate = null);

/// <summary>Dữ liệu tạo vật tư mới.</summary>
public sealed record CreateMaterialRequest(
    string MaterialCode,
    string MaterialName,
    string? Description,
    int CategoryId,
    int UomId,
    int? DefaultWarehouseId,
    int? DestinationWarehouseId,
    bool BudgetRequired,
    bool PackingRequired,
    decimal MasterMaterialSize,
    bool FIFORequired,
    decimal StandardPrice,
    decimal? MinStockLevel,
    int? SupplierId = null,
    bool AllowSizeRounding = false,
    string MaterialRoutingType = "Normal",
    int? DefaultBinId = null,
    DateOnly? ExpiryDate = null);

/// <summary>
/// Dữ liệu cập nhật vật tư. RowVersion là chuỗi base64 lấy từ lần đọc trước,
/// dùng cho optimistic concurrency (QĐ-03).
/// </summary>
public sealed record UpdateMaterialRequest(
    string MaterialName,
    string? Description,
    int CategoryId,
    int UomId,
    int? DefaultWarehouseId,
    int? DestinationWarehouseId,
    bool BudgetRequired,
    bool PackingRequired,
    decimal MasterMaterialSize,
    bool FIFORequired,
    decimal StandardPrice,
    decimal? MinStockLevel,
    bool IsActive,
    string RowVersion,
    int? SupplierId = null,
    bool AllowSizeRounding = false,
    string MaterialRoutingType = "Normal",
    int? DefaultBinId = null,
    DateOnly? ExpiryDate = null);

/// <summary>Quy đổi đa đơn vị tính cho một vật tư (vd: 1 Thùng = 120 Cái).</summary>
public sealed record MaterialUomConversionDto(
    int Id,
    int MaterialId,
    int FromUomId,
    string FromUomCode,
    string FromUomName,
    int ToUomId,
    string ToUomCode,
    string ToUomName,
    decimal ConversionFactor,
    bool IsDefaultPurchaseUom,
    bool IsActive);

public sealed record UpsertMaterialUomConversionRequest(
    int FromUomId,
    int ToUomId,
    decimal ConversionFactor,
    bool IsDefaultPurchaseUom = false);
