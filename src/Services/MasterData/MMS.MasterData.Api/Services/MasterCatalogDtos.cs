namespace MMS.MasterData;

/// <summary>
/// Bộ lọc danh sách nhà cung cấp. Mỗi cột text một thuộc tính riêng thay cho
/// một ô tìm kiếm gộp: ô gộp phải OR qua mọi cột nên quét toàn bảng.
/// </summary>
public sealed class SupplierFilter
{
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? ContactName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
}

/// <summary>Nhà cung cấp (Master Supplier).</summary>
public sealed record SupplierDto(
    int Id,
    string Code,
    string Name,
    string? ContactName,
    string? Email,
    string? Phone,
    string? Address,
    bool IsActive,
    DateTime CreatedAt,
    string RowVersion);

public sealed record CreateSupplierRequest(
    string Code,
    string Name,
    string? ContactName,
    string? Email,
    string? Phone,
    string? Address);

public sealed record UpdateSupplierRequest(
    string Name,
    string? ContactName,
    string? Email,
    string? Phone,
    string? Address,
    bool IsActive,
    string RowVersion);

/// <summary>Nhóm vật tư (Master Category).</summary>
public sealed record MaterialCategoryDto(
    int Id,
    string Code,
    string Name,
    bool IsActive,
    DateTime CreatedAt,
    int MaterialCount);

public sealed record CreateMaterialCategoryRequest(
    string Code,
    string Name);

public sealed record UpdateMaterialCategoryRequest(
    string Name,
    bool IsActive);

/// <summary>Đơn vị tính (Master UoM).</summary>
public sealed record UnitOfMeasureDto(
    int Id,
    string Code,
    string Name,
    byte DecimalPlaces,
    bool IsActive,
    int MaterialCount);

public sealed record CreateUnitOfMeasureRequest(
    string Code,
    string Name,
    byte DecimalPlaces);

public sealed record UpdateUnitOfMeasureRequest(
    string Name,
    byte DecimalPlaces,
    bool IsActive);

/// <summary>Lý do thiếu hàng (Master Shortage Reason) dùng cho Picking &amp; Receiving.</summary>
public sealed record ShortageReasonDto(
    int Id,
    string Code,
    string NameEn,
    string NameVi,
    string Scope,
    int SortOrder,
    bool IsActive,
    DateTime CreatedAt);

public sealed record CreateShortageReasonRequest(
    string NameEn,
    string NameVi,
    string Scope,
    int? SortOrder);

public sealed record UpdateShortageReasonRequest(
    string NameEn,
    string NameVi,
    string Scope,
    int SortOrder,
    bool IsActive);
