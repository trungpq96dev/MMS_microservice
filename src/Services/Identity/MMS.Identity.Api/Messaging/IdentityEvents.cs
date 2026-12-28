namespace MMS.Identity.Messaging;

/// <summary>
/// Đọc trạng thái hiện tại rồi xếp vào Outbox, trong transaction của nơi gọi.
/// UPDLOCK giữ dòng tới khi commit nên thứ tự event khớp thứ tự thay đổi.
/// </summary>
public sealed class IdentityEvents(IUnitOfWork uow, IOutbox outbox)
{
    private const string UserSql =
        "SELECT Id, UserName, FullName, DepartmentId, IsActive, Email, PhoneNumber, JobTitle FROM dbo.Users WITH (UPDLOCK, HOLDLOCK)";

    private const string RoleSql = "SELECT Id, Code, IsActive FROM dbo.Roles WITH (UPDLOCK, HOLDLOCK)";

    public async Task UserChangedAsync(int id, CancellationToken ct) =>
        await EnqueueUserAsync((await uow.QueryAsync<UserRow>(UserSql + " WHERE Id = @id;", new { id }, ct)).Single(), ct);

    public async Task RoleChangedAsync(int id, CancellationToken ct) =>
        await EnqueueRoleAsync((await uow.QueryAsync<RoleRow>(RoleSql + " WHERE Id = @id;", new { id }, ct)).Single(), ct);

    public async Task PublishAllAsync(CancellationToken ct)
    {
        foreach (var user in (await uow.QueryAsync<UserRow>(UserSql + " ORDER BY Id;", null, ct)).ToList())
        {
            await EnqueueUserAsync(user, ct);
        }

        foreach (var role in (await uow.QueryAsync<RoleRow>(RoleSql + " ORDER BY Id;", null, ct)).ToList())
        {
            await EnqueueRoleAsync(role, ct);
        }
    }

    private async Task EnqueueUserAsync(UserRow u, CancellationToken ct)
    {
        var roles = await uow.QueryAsync<string>(
            """
            SELECT r.Code
            FROM dbo.UserRoles ur
            JOIN dbo.Roles r ON r.Id = ur.RoleId
            WHERE ur.UserId = @Id AND r.IsActive = 1
            ORDER BY r.Code;
            """, new { u.Id }, ct);

        await outbox.EnqueueAsync(new UserChanged(
            u.Id, u.UserName, u.FullName, u.DepartmentId, u.IsActive, u.Email, u.PhoneNumber, u.JobTitle,
            roles.ToList()), ct);
    }

    private async Task EnqueueRoleAsync(RoleRow role, CancellationToken ct)
    {
        var codes = await uow.QueryAsync<string>(
            """
            SELECT p.Code
            FROM dbo.RolePermissions rp
            JOIN dbo.Permissions p ON p.Id = rp.PermissionId
            WHERE rp.RoleId = @Id
            ORDER BY p.Code;
            """, new { role.Id }, ct);

        await outbox.EnqueueAsync(new RolePermissionsChanged(role.Id, role.Code, role.IsActive, codes.ToList()), ct);
    }

    private sealed record UserRow(
        int Id, string UserName, string FullName, int? DepartmentId, bool IsActive,
        string? Email, string? PhoneNumber, string? JobTitle);

    private sealed record RoleRow(int Id, string Code, bool IsActive);
}

public sealed class IdentitySnapshot(IdentityEvents events) : ISnapshotSource
{
    public string Name => "identity:v4";
    public Task PublishAsync(CancellationToken ct) => events.PublishAllAsync(ct);
}
