namespace MMS.Requisition.Replicas;

/* Dữ liệu của Identity và MasterData, đọc từ bản sao tại chỗ. Chỉ đọc. */

public sealed class User
{
    public int     Id { get; init; }
    public string  UserName { get; init; } = "";
    public string  FullName { get; init; } = "";
    public string? Email { get; init; }
    public string? PhoneNumber { get; init; }
    public int?    DepartmentId { get; init; }
    public bool    IsActive { get; init; }
}

public sealed record Department(int Id, string Code, string Name, bool IsActive, int? ManagerUserId);

public sealed record WarehouseInfo(int Id, string Code, string Name, bool IsActive);

public interface IUserRepository
{
    Task<User?> GetByIdAsync(int id, CancellationToken ct = default);

    /// <summary>Id người dùng đang hoạt động, giữ vai trò này trong phòng ban, theo Id tăng dần.</summary>
    Task<IReadOnlyList<int>> GetActiveIdsByRoleAsync(string roleCode, int departmentId, CancellationToken ct = default);
}

public interface IDepartmentRepository
{
    Task<Department?> GetByIdAsync(int id, CancellationToken ct = default);
}

public interface IMaterialRepository
{
    Task<Material?> GetByIdAsync(int id, CancellationToken ct = default);
}

public interface IWarehouseRepository
{
    Task<WarehouseInfo?> GetByIdAsync(int id, CancellationToken ct = default);
}

public sealed class UserRepository(IUnitOfWork uow) : IUserRepository
{
    public Task<User?> GetByIdAsync(int id, CancellationToken ct = default) =>
        uow.QueryFirstOrDefaultAsync<User>(
            """
            SELECT Id, UserName, FullName, Email, PhoneNumber, DepartmentId, IsActive
            FROM dbo.UserReplicas WHERE Id = @id;
            """, new { id }, ct);

    public async Task<IReadOnlyList<int>> GetActiveIdsByRoleAsync(
        string roleCode, int departmentId, CancellationToken ct = default) =>
        (await uow.QueryAsync<int>(
            """
            SELECT u.Id
            FROM dbo.UserReplicas u
            WHERE u.IsActive = 1 AND u.DepartmentId = @departmentId AND u.Email <> N''
              AND EXISTS (SELECT 1 FROM OPENJSON(u.Roles) r WHERE r.value = @roleCode)
            ORDER BY u.Id;
            """, new { roleCode, departmentId }, ct)).ToList();
}

public sealed class DepartmentRepository(IUnitOfWork uow) : IDepartmentRepository
{
    public Task<Department?> GetByIdAsync(int id, CancellationToken ct = default) =>
        uow.QueryFirstOrDefaultAsync<Department>(
            "SELECT Id, Code, Name, IsActive, ManagerUserId FROM dbo.DepartmentReplicas WHERE Id = @id;", new { id }, ct);
}

public sealed class MaterialRepository(IUnitOfWork uow) : IMaterialRepository
{
    public Task<Material?> GetByIdAsync(int id, CancellationToken ct = default) =>
        uow.QueryFirstOrDefaultAsync<Material>(
            """
            SELECT m.*, u.Code AS UomCode, w.Code AS DefaultWarehouseCode, dw.Code AS DestinationWarehouseCode
            FROM dbo.MaterialReplicas m
            LEFT JOIN dbo.UnitReplicas u       ON u.Id = m.UomId
            LEFT JOIN dbo.WarehouseReplicas w  ON w.Id = m.DefaultWarehouseId
            LEFT JOIN dbo.WarehouseReplicas dw ON dw.Id = m.DestinationWarehouseId
            WHERE m.Id = @id;
            """, new { id }, ct);
}

public sealed class WarehouseRepository(IUnitOfWork uow) : IWarehouseRepository
{
    public Task<WarehouseInfo?> GetByIdAsync(int id, CancellationToken ct = default) =>
        uow.QueryFirstOrDefaultAsync<WarehouseInfo>(
            "SELECT Id, Code, Name, IsActive FROM dbo.WarehouseReplicas WHERE Id = @id;", new { id }, ct);
}
