namespace MMS.MasterData.Features.Warehouses;

public interface IWarehouseRepository
{
    Task<PagedResult<Warehouse>> SearchAsync(PagedQuery query, CancellationToken cancellationToken = default);

    Task<Warehouse?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    Task<Warehouse?> GetByCodeAsync(string code, CancellationToken cancellationToken = default);

    Task<int> InsertAsync(Warehouse warehouse, CancellationToken cancellationToken = default);

    Task<int> UpdateAsync(Warehouse warehouse, byte[] rowVersion, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<WarehouseBin>> GetBinsAsync(int warehouseId, CancellationToken cancellationToken = default);

    Task<int> InsertBinAsync(WarehouseBin bin, CancellationToken cancellationToken = default);
}
