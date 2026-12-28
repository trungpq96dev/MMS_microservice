namespace MMS.MasterData.Features.Excel;

/// <summary>
/// Một dòng vật tư chờ merge.
///
/// Các cờ và số là nullable có chủ đích: <c>null</c> nghĩa là file không gửi
/// cột ấy hoặc để ô trống, và merge sẽ giữ nguyên giá trị đang có thay vì
/// ghi đè bằng mặc định (B14).
/// </summary>
public sealed record StgMaterialRow(
    int RowNumber, string? MaterialCode, string? MaterialName, string? Description,
    string? CategoryCode, string? UomCode, string? SupplierCode,
    string? DefaultWarehouseCode, string? DestinationWarehouseCode,
    string? DefaultBinCode, DateTime? ExpiryDate,
    bool? BudgetRequired, bool? PackingRequired, decimal? MasterMaterialSize,
    bool? AllowSizeRounding, bool? FIFORequired, decimal? StandardPrice,
    decimal? MinStockLevel, bool? IsActive, bool IsValid, string? ErrorMessage);

public sealed record StgCategoryRow(
    int RowNumber, string? Code, string? Name, bool IsActive, bool IsValid, string? ErrorMessage);

public sealed record StgUnitRow(
    int RowNumber, string? Code, string? Name, byte DecimalPlaces, bool IsActive, bool IsValid, string? ErrorMessage);

public sealed record StgSupplierRow(
    int RowNumber, string? Code, string? Name, string? ContactName,
    string? Email, string? Phone, string? Address, bool IsActive, bool IsValid, string? ErrorMessage);

public sealed record StgWarehouseRow(
    int RowNumber, string? Code, string? Name, string? WarehouseType,
    string? Description, bool IsActive, bool IsValid, string? ErrorMessage);

public sealed record StgDepartmentRow(
    int RowNumber, string? Code, string? Name, string? ManagerUserName,
    bool IsActive, bool IsValid, string? ErrorMessage);
