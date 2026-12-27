namespace MMS.Contracts;

/// <summary>
/// Sự kiện đi giữa các service. Mỗi event mang đủ dữ liệu để bên nhận cập nhật
/// bản sao của mình mà không phải gọi ngược lại service gốc.
/// Chỉ được THÊM trường tùy chọn; đổi nghĩa thì tạo event mới.
/// </summary>
public interface IIntegrationEvent
{
    static abstract string RoutingKey { get; }
}

/// <summary>Identity phát khi người dùng được tạo, sửa, khóa hoặc mở khóa.</summary>
public sealed record UserChanged(
    int Id, string UserName, string FullName, int? DepartmentId, bool IsActive,
    string? Email = null, string? PhoneNumber = null, string? JobTitle = null,
    IReadOnlyList<string>? Roles = null) : IIntegrationEvent
{
    public static string RoutingKey => "identity.user.changed";
}

/// <summary>Identity phát khi vai trò hoặc bộ quyền của vai trò thay đổi.</summary>
public sealed record RolePermissionsChanged(
    int RoleId, string RoleCode, bool IsActive, IReadOnlyList<string> Permissions) : IIntegrationEvent
{
    public static string RoutingKey => "identity.role-permissions.changed";
}

/// <summary>MasterData phát khi phòng ban được tạo hoặc sửa.</summary>
public sealed record DepartmentChanged(int Id, string Code, string Name, bool IsActive, int? ManagerUserId = null)
    : IIntegrationEvent
{
    public static string RoutingKey => "masterdata.department.changed";
}
