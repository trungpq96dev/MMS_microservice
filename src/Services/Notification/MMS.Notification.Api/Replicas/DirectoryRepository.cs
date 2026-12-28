namespace MMS.Notification.Replicas;

/// <summary>Tra tên gọi và người nhận từ bản sao của Identity và MasterData.</summary>
public sealed class DirectoryRepository(IUnitOfWork uow)
{
    public async Task<IReadOnlyList<NotificationRecipient>> GetRecipientsByRoleAsync(
        string roleCode, int? departmentId = null, CancellationToken ct = default) =>
        (await uow.QueryAsync<NotificationRecipient>(
            """
            SELECT u.Id AS UserId, u.FullName, u.Email
            FROM dbo.UserReplicas u
            WHERE u.IsActive = 1 AND u.Email <> N'' AND (@departmentId IS NULL OR u.DepartmentId = @departmentId)
              AND EXISTS (SELECT 1 FROM OPENJSON(u.Roles) r WHERE r.value = @roleCode)
            ORDER BY u.Id;
            """, new { roleCode, departmentId }, ct)).ToList();

    public Task<NotificationRecipient?> GetRecipientAsync(int userId, CancellationToken ct = default) =>
        uow.QueryFirstOrDefaultAsync<NotificationRecipient>(
            "SELECT Id AS UserId, FullName, ISNULL(Email, N'') AS Email FROM dbo.UserReplicas WHERE Id = @userId;", new { userId }, ct);

    public Task<NotificationRecipient?> GetDepartmentManagerAsync(int departmentId, CancellationToken ct = default) =>
        uow.QueryFirstOrDefaultAsync<NotificationRecipient>(
            """
            SELECT u.Id AS UserId, u.FullName, u.Email
            FROM dbo.DepartmentReplicas d JOIN dbo.UserReplicas u ON u.Id = d.ManagerUserId
            WHERE d.Id = @departmentId AND u.IsActive = 1 AND u.Email <> N'';
            """, new { departmentId }, ct);

    public Task<string?> GetUserNameAsync(int userId, CancellationToken ct = default) =>
        uow.QueryFirstOrDefaultAsync<string?>("SELECT UserName FROM dbo.UserReplicas WHERE Id = @userId;", new { userId }, ct);

    public Task<string?> GetDepartmentNameAsync(int id, CancellationToken ct = default) =>
        uow.QueryFirstOrDefaultAsync<string?>("SELECT Name FROM dbo.DepartmentReplicas WHERE Id = @id;", new { id }, ct);

    public Task<string?> GetBinCodeAsync(int? id, CancellationToken ct = default) =>
        uow.QueryFirstOrDefaultAsync<string?>("SELECT Code FROM dbo.BinReplicas WHERE Id = @id;", new { id }, ct);

    public async Task<CodeName> GetWarehouseAsync(int id, CancellationToken ct = default) =>
        await uow.QueryFirstOrDefaultAsync<CodeName>("SELECT Code, Name FROM dbo.WarehouseReplicas WHERE Id = @id;", new { id }, ct)
        ?? new CodeName($"#{id}", "");

    public Task<SupplierInfo?> GetSupplierAsync(int? id, CancellationToken ct = default) =>
        uow.QueryFirstOrDefaultAsync<SupplierInfo>("SELECT Code, Name, Email FROM dbo.SupplierReplicas WHERE Id = @id;", new { id }, ct);

    /// <summary>Thiếu vật tư thì ném lỗi để event được giao lại, thay vì gửi thư có dòng trống.</summary>
    public async Task<IReadOnlyDictionary<int, MaterialInfo>> GetMaterialsAsync(IEnumerable<int> ids, CancellationToken ct = default)
    {
        var wanted = ids.Distinct().ToList();
        var found  = (await uow.QueryAsync<MaterialInfo>(
            """
            SELECT m.Id, m.MaterialCode, m.MaterialName, u.Code AS UomCode
            FROM dbo.MaterialReplicas m JOIN dbo.UnitReplicas u ON u.Id = m.UomId
            WHERE m.Id IN @wanted;
            """, new { wanted }, ct)).ToDictionary(m => m.Id);

        return found.Count == wanted.Count
            ? found
            : throw new InvalidOperationException("Chưa nhận đủ dữ liệu vật tư từ MasterData.");
    }
}

public sealed record CodeName(string Code, string Name);
public sealed record SupplierInfo(string Code, string Name, string? Email);
public sealed record MaterialInfo(int Id, string MaterialCode, string MaterialName, string UomCode);
