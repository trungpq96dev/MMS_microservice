namespace MMS.MasterData.Features.Suppliers;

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
