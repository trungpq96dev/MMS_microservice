namespace MMS.Identity.Features.Roles;

public sealed class RbacRepository : IRbacRepository
{
    private readonly IUnitOfWork _uow;

    public RbacRepository(IUnitOfWork uow) => _uow = uow;

    public async Task<IReadOnlyList<PermissionItemDto>> ListPermissionsAsync(CancellationToken ct = default)
    {
        var rows = await _uow.QuerySpAsync<PermRow>("dbo.usp_Permissions_ListAll", null, ct);
        return rows.Select(p => new PermissionItemDto(
            p.Id, p.Code, p.ModuleGroup, p.MenuKey, p.MenuLabel,
            p.ActionType, p.Name, p.Description, p.SortOrder)).ToList();
    }

    public async Task<IReadOnlyDictionary<int, List<string>>> ListAllRolePermissionCodesAsync(CancellationToken ct = default)
    {
        var rows = await _uow.QuerySpAsync<RolePermRow>("dbo.usp_Roles_ListPermissionCodes", null, ct);
        var map = new Dictionary<int, List<string>>();
        foreach (var r in rows)
        {
            if (!map.TryGetValue(r.RoleId, out var list))
            {
                list = [];
                map[r.RoleId] = list;
            }
            list.Add(r.PermissionCode);
        }
        return map;
    }

    public async Task<IReadOnlyList<string>> GetEffectivePermissionsAsync(int userId, CancellationToken ct = default)
    {
        var codes = await _uow.QuerySpAsync<string>(
            "dbo.usp_Users_GetEffectivePermissions", new { UserId = userId }, ct);
        return codes.ToList();
    }

    public Task<int> InsertRoleAsync(string code, string name, string? description, bool isActive, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Roles_Insert",
            new { Code = code, Name = name, Description = description, IsActive = isActive }, ct);

    public Task<int> SetRolePermissionsAsync(
        int roleId, IReadOnlyCollection<string> permissionCodes, int? grantedByUserId, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Roles_SetPermissions",
            new
            {
                RoleId          = roleId,
                PermissionCodes = string.Join(',', permissionCodes.Distinct(StringComparer.OrdinalIgnoreCase)),
                GrantedByUserId = grantedByUserId,
            }, ct);

    private sealed class PermRow
    {
        public int     Id { get; set; }
        public string  Code { get; set; } = string.Empty;
        public string  ModuleGroup { get; set; } = string.Empty;
        public string  MenuKey { get; set; } = string.Empty;
        public string  MenuLabel { get; set; } = string.Empty;
        public string  ActionType { get; set; } = string.Empty;
        public string  Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public int     SortOrder { get; set; }
    }

    private sealed class RolePermRow
    {
        public int    RoleId { get; set; }
        public string RoleCode { get; set; } = string.Empty;
        public string PermissionCode { get; set; } = string.Empty;
    }
}
