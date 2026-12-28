namespace MMS.Identity.Features.Roles;

/// <summary>Kho dữ liệu phân quyền động (dbo.Permissions &amp; dbo.RolePermissions).</summary>
public interface IRbacRepository
{
    Task<IReadOnlyList<PermissionItemDto>> ListPermissionsAsync(CancellationToken ct = default);

    Task<IReadOnlyDictionary<int, List<string>>> ListAllRolePermissionCodesAsync(CancellationToken ct = default);

    Task<IReadOnlyList<string>> GetEffectivePermissionsAsync(int userId, CancellationToken ct = default);

    Task<int> InsertRoleAsync(string code, string name, string? description, bool isActive, CancellationToken ct = default);

    Task<int> SetRolePermissionsAsync(
        int roleId, IReadOnlyCollection<string> permissionCodes, int? grantedByUserId, CancellationToken ct = default);
}
