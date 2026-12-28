namespace MMS.Procurement.Replicas;

/* Dữ liệu của Identity và MasterData, đọc từ bản sao tại chỗ. Chỉ đọc. */

public sealed record User(int Id, string FullName, int? DepartmentId);

public sealed record WarehouseInfo(int Id, string Code, string Name, bool IsActive);

public sealed record WarehouseBin(int Id, string Code);

public sealed record Supplier(int Id, string Code, string Name, string? Email, bool IsActive);

public interface IUserRepository
{
    Task<User?> GetByIdAsync(int id, CancellationToken ct = default);
}

public interface IDepartmentRepository
{
    Task<int?> FirstIdAsync(CancellationToken ct = default);
}

public interface IMaterialRepository
{
    Task<Material?> GetByIdAsync(int id, CancellationToken ct = default);
}

public interface IWarehouseRepository
{
    Task<WarehouseInfo?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<IReadOnlyList<WarehouseBin>> GetBinsAsync(int warehouseId, CancellationToken ct = default);
    Task<int?> FirstActiveIdAsync(CancellationToken ct = default);
}

public interface ISupplierRepository
{
    Task<Supplier?> GetSupplierByIdAsync(int id, CancellationToken ct = default);
}

public sealed class UserRepository(IUnitOfWork uow) : IUserRepository
{
    public Task<User?> GetByIdAsync(int id, CancellationToken ct = default) =>
        uow.QueryFirstOrDefaultAsync<User>(
            "SELECT Id, FullName, DepartmentId FROM dbo.UserReplicas WHERE Id = @id;", new { id }, ct);
}

public sealed class DepartmentRepository(IUnitOfWork uow) : IDepartmentRepository
{
    public Task<int?> FirstIdAsync(CancellationToken ct = default) =>
        uow.QueryFirstOrDefaultAsync<int?>("SELECT TOP (1) Id FROM dbo.DepartmentReplicas ORDER BY Code;", null, ct);
}

public sealed class MaterialRepository(IUnitOfWork uow) : IMaterialRepository
{
    public Task<Material?> GetByIdAsync(int id, CancellationToken ct = default) =>
        uow.QueryFirstOrDefaultAsync<Material>("SELECT * FROM dbo.MaterialReplicas WHERE Id = @id;", new { id }, ct);
}

public sealed class WarehouseRepository(IUnitOfWork uow) : IWarehouseRepository
{
    public Task<WarehouseInfo?> GetByIdAsync(int id, CancellationToken ct = default) =>
        uow.QueryFirstOrDefaultAsync<WarehouseInfo>(
            "SELECT Id, Code, Name, IsActive FROM dbo.WarehouseReplicas WHERE Id = @id;", new { id }, ct);

    public async Task<IReadOnlyList<WarehouseBin>> GetBinsAsync(int warehouseId, CancellationToken ct = default) =>
        (await uow.QueryAsync<WarehouseBin>(
            "SELECT Id, Code FROM dbo.BinReplicas WHERE WarehouseId = @warehouseId;", new { warehouseId }, ct)).ToList();

    public Task<int?> FirstActiveIdAsync(CancellationToken ct = default) =>
        uow.QueryFirstOrDefaultAsync<int?>(
            "SELECT TOP (1) Id FROM dbo.WarehouseReplicas WHERE IsActive = 1 ORDER BY Code;", null, ct);
}

public sealed class SupplierRepository(IUnitOfWork uow) : ISupplierRepository
{
    public Task<Supplier?> GetSupplierByIdAsync(int id, CancellationToken ct = default) =>
        uow.QueryFirstOrDefaultAsync<Supplier>(
            "SELECT Id, Code, Name, Email, IsActive FROM dbo.SupplierReplicas WHERE Id = @id;", new { id }, ct);
}
