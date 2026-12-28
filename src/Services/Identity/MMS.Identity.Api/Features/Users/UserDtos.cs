namespace MMS.Identity.Features.Users;

/// <summary>
/// Bộ lọc danh sách người dùng. Mỗi cột text một thuộc tính riêng thay cho một
/// ô tìm kiếm gộp: ô gộp phải OR qua mọi cột nên quét toàn bảng. Cột Email &
/// Phone hiển thị chung nên dùng chung một thuộc tính.
/// </summary>
public sealed class UserFilter
{
    public string? UserName { get; set; }
    public string? FullName { get; set; }
    public string? Contact { get; set; }
    public string? Department { get; set; }
    public string? JobTitle { get; set; }
}

/// <summary>Người dùng cho màn hình quản trị System -> Users.</summary>
public sealed record UserAdminDto(
    int Id,
    string UserName,
    string FullName,
    string Email,
    int? DepartmentId,
    string? DepartmentName,
    string? PhoneNumber,
    bool IsActive,
    bool MustChangePassword,
    DateTime? LastLoginAt,
    DateTime CreatedAt,
    IReadOnlyList<string> Roles,
    string RowVersion,
    string? JobTitle = null);

public sealed record CreateUserRequest(
    string UserName,
    string Password,
    string FullName,
    string Email,
    int? DepartmentId,
    string? PhoneNumber,
    IReadOnlyList<int> RoleIds,
    bool MustChangePassword = false,
    string? JobTitle = null);

public sealed record UpdateUserRequest(
    string FullName,
    string Email,
    int? DepartmentId,
    string? PhoneNumber,
    bool IsActive,
    bool MustChangePassword,
    IReadOnlyList<int> RoleIds,
    string RowVersion,
    string? JobTitle = null);

public sealed record ResetUserPasswordRequest(
    string NewPassword,
    bool MustChangePassword = true);
