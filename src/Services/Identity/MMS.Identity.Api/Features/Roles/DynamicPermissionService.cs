namespace MMS.Identity.Features.Roles;

/// <summary>
/// Bộ nhớ đệm in-process dùng chung giữa mọi request cho ánh xạ RoleCode -&gt; tập Permission.Code.
/// Khi Admin thay đổi phân quyền ở System -&gt; Roles, gọi Invalidate() để có hiệu lực ngay lập tức.
/// </summary>
public sealed class PermissionCacheStore
{
    // Invalidate chỉ tới được tiến trình vừa sửa quyền; các bản khác tự đọc lại sau tối đa 10 giây.
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(10);
    private volatile Entry? _entry;

    public IReadOnlyDictionary<string, HashSet<string>>? Snapshot =>
        _entry is { } e && e.ExpiresAt > DateTime.UtcNow ? e.Map : null;

    public void Set(IReadOnlyDictionary<string, HashSet<string>> map) => _entry = new Entry(map, DateTime.UtcNow.Add(Ttl));

    public void Invalidate() => _entry = null;

    private sealed record Entry(IReadOnlyDictionary<string, HashSet<string>> Map, DateTime ExpiresAt);
}

/// <summary>Kiểm tra và trả về tập quyền động từ bảng dbo.Permissions / dbo.RolePermissions.</summary>
public sealed class DynamicPermissionService : IPermissionChecker
{
    private readonly PermissionCacheStore _store;
    private readonly IUserRepository      _users;
    private readonly IRbacRepository      _rbac;

    public DynamicPermissionService(
        PermissionCacheStore store,
        IUserRepository users,
        IRbacRepository rbac)
    {
        _store = store;
        _users = users;
        _rbac  = rbac;
    }

    public void Invalidate() => _store.Invalidate();

    public async Task<IReadOnlyDictionary<string, HashSet<string>>> GetRolePermissionMapAsync(
        CancellationToken ct = default)
    {
        var cached = _store.Snapshot;
        if (cached is not null)
        {
            return cached;
        }

        var roles         = await _users.ListAllRolesAsync(ct);
        var permsByRoleId = await _rbac.ListAllRolePermissionCodesAsync(ct);

        var map = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var role in roles)
        {
            if (!role.IsActive)
            {
                continue;
            }

            var set = permsByRoleId.TryGetValue(role.Id, out var list)
                ? new HashSet<string>(list, StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            map[role.Code] = set;
        }

        _store.Set(map);
        return map;
    }

    public async Task<bool> HasAnyPermissionAsync(
        IEnumerable<string> roleCodes,
        IReadOnlyCollection<string> requiredPermissions,
        CancellationToken ct = default)
    {
        var roles = roleCodes as IReadOnlyCollection<string> ?? roleCodes.ToList();
        if (roles.Count == 0)
        {
            return false;
        }

        // Admin luôn có toàn quyền để không bao giờ tự khóa hệ thống.
        if (roles.Any(r => string.Equals(r, RoleCodes.Admin, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        if (requiredPermissions.Count == 0)
        {
            return true;
        }

        var map = await GetRolePermissionMapAsync(ct);
        foreach (var role in roles)
        {
            if (!map.TryGetValue(role, out var granted))
            {
                continue;
            }

            foreach (var req in requiredPermissions)
            {
                if (granted.Contains(req))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public async Task<IReadOnlyList<string>> GetEffectivePermissionsAsync(
        IEnumerable<string> roleCodes,
        CancellationToken ct = default)
    {
        var roles = roleCodes as IReadOnlyCollection<string> ?? roleCodes.ToList();
        if (roles.Count == 0)
        {
            return [];
        }

        if (roles.Any(r => string.Equals(r, RoleCodes.Admin, StringComparison.OrdinalIgnoreCase)))
        {
            var all = await _rbac.ListPermissionsAsync(ct);
            return all.Select(p => p.Code).OrderBy(c => c, StringComparer.Ordinal).ToList();
        }

        var map   = await GetRolePermissionMapAsync(ct);
        var union = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var role in roles)
        {
            if (map.TryGetValue(role, out var granted))
            {
                union.UnionWith(granted);
            }
        }

        return union.OrderBy(c => c, StringComparer.Ordinal).ToList();
    }
}
