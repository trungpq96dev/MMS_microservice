using System.Text.Json;
using MMS.Contracts;

namespace MMS.BuildingBlocks;

public interface IPermissionChecker
{
    Task<bool> HasAnyPermissionAsync(
        IEnumerable<string> roleCodes, IReadOnlyCollection<string> requiredPermissions, CancellationToken ct = default);
}

/// <summary>
/// Kiểm quyền trên bản sao dbo.RolePermissionReplicas, nên service vẫn phân
/// quyền được khi Identity đang tắt. Cache ngắn hạn vì chỉ một instance nhận
/// event; các instance khác tự đọc lại sau tối đa 10 giây.
/// </summary>
public sealed class ReplicaPermissionChecker(IUnitOfWork uow, ReplicaPermissionCache cache) : IPermissionChecker
{
    public async Task<bool> HasAnyPermissionAsync(
        IEnumerable<string> roleCodes, IReadOnlyCollection<string> requiredPermissions, CancellationToken ct = default)
    {
        var roles = roleCodes.ToList();

        if (roles.Count == 0)
        {
            return false;
        }

        // Admin luôn có toàn quyền để không bao giờ tự khóa hệ thống.
        if (requiredPermissions.Count == 0 || roles.Contains(RoleCodes.Admin, StringComparer.OrdinalIgnoreCase))
        {
            return true;
        }

        var map = cache.Current ?? cache.Set(await LoadAsync(ct));

        return roles.Any(role => map.TryGetValue(role, out var granted) && requiredPermissions.Any(granted.Contains));
    }

    private async Task<Dictionary<string, HashSet<string>>> LoadAsync(CancellationToken ct)
    {
        var rows = await uow.QueryAsync<Row>(
            "SELECT RoleCode, Permissions FROM dbo.RolePermissionReplicas WHERE IsActive = 1;", null, ct);

        return rows.ToDictionary(
            r => r.RoleCode,
            r => new HashSet<string>(
                JsonSerializer.Deserialize<string[]>(r.Permissions) ?? [], StringComparer.OrdinalIgnoreCase),
            StringComparer.OrdinalIgnoreCase);
    }

    private sealed class Row
    {
        public string RoleCode { get; init; } = "";
        public string Permissions { get; init; } = "[]";
    }
}

public sealed class ReplicaPermissionCache(IDateTimeProvider clock)
{
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(10);
    private volatile Entry? _entry;

    public Dictionary<string, HashSet<string>>? Current =>
        _entry is { } e && e.ExpiresAt > clock.UtcNow ? e.Map : null;

    public Dictionary<string, HashSet<string>> Set(Dictionary<string, HashSet<string>> map)
    {
        _entry = new Entry(map, clock.UtcNow.Add(Ttl));
        return map;
    }

    public void Invalidate() => _entry = null;

    private sealed record Entry(Dictionary<string, HashSet<string>> Map, DateTime ExpiresAt);
}

public sealed class RolePermissionsReplicaHandler(IUnitOfWork uow, ReplicaPermissionCache cache)
    : IIntegrationEventHandler<RolePermissionsChanged>
{
    public async Task HandleAsync(RolePermissionsChanged e, MessageContext context, CancellationToken ct)
    {
        await uow.ExecuteAsync(
            """
            MERGE dbo.RolePermissionReplicas WITH (HOLDLOCK) AS t
            USING (SELECT @RoleId AS RoleId) AS s ON t.RoleId = s.RoleId
            WHEN MATCHED AND t.Version < @Version THEN
                UPDATE SET RoleCode = @RoleCode, IsActive = @IsActive, Permissions = @Permissions, Version = @Version
            WHEN NOT MATCHED THEN
                INSERT (RoleId, RoleCode, IsActive, Permissions, Version)
                VALUES (@RoleId, @RoleCode, @IsActive, @Permissions, @Version);
            """,
            new
            {
                e.RoleId, e.RoleCode, e.IsActive,
                Permissions = JsonSerializer.Serialize(e.Permissions),
                Version     = context.Sequence
            }, ct);

        context.OnCommitted(() =>
        {
            cache.Invalidate();
            return Task.CompletedTask;
        });
    }
}
