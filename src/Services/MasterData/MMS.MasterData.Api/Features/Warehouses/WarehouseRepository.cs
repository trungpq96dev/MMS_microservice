namespace MMS.MasterData.Features.Warehouses;

public sealed class WarehouseRepository : IWarehouseRepository
{
    private readonly IUnitOfWork _uow;

    public WarehouseRepository(IUnitOfWork uow) => _uow = uow;

    public async Task<PagedResult<Warehouse>> SearchAsync(
        PagedQuery query, CancellationToken cancellationToken = default)
    {
        var parameters = new
        {
            Search   = query.Search,
            IsActive = query.IsActive,
            SortBy   = query.SortBy,
            SortDesc = query.SortDescending,
            Offset   = query.Offset,
            PageSize = query.PageSize
        };

        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_Warehouses_Search", parameters, cancellationToken);

        var total = await grid.ReadSingleAsync<int>();
        var items = (await grid.ReadAsync<Warehouse>()).ToList();

        return new PagedResult<Warehouse>(items, query.Page, query.PageSize, total);
    }

    public Task<Warehouse?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
        _uow.QueryFirstOrDefaultSpAsync<Warehouse>(
            "dbo.usp_Warehouses_GetById", new { Id = id }, cancellationToken);

    public Task<Warehouse?> GetByCodeAsync(string code, CancellationToken cancellationToken = default) =>
        _uow.QueryFirstOrDefaultSpAsync<Warehouse>(
            "dbo.usp_Warehouses_GetByCode", new { Code = code }, cancellationToken);

    public Task<int> InsertAsync(Warehouse warehouse, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Warehouses_Insert",
            new
            {
                warehouse.Code,
                warehouse.Name,
                warehouse.WarehouseType,
                warehouse.Description,
                warehouse.IsActive,
                warehouse.CreatedAt,
                warehouse.CreatedBy
            },
            cancellationToken);

    public Task<int> UpdateAsync(Warehouse warehouse, byte[] rowVersion, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Warehouses_Update",
            new
            {
                warehouse.Id,
                warehouse.Name,
                warehouse.WarehouseType,
                warehouse.Description,
                warehouse.IsActive,
                warehouse.UpdatedAt,
                warehouse.UpdatedBy,
                RowVersion = rowVersion
            },
            cancellationToken);

    public async Task<IReadOnlyList<WarehouseBin>> GetBinsAsync(
        int warehouseId, CancellationToken cancellationToken = default)
    {
        var rows = await _uow.QuerySpAsync<WarehouseBin>(
            "dbo.usp_WarehouseBins_GetByWarehouse",
            new { WarehouseId = warehouseId },
            cancellationToken);

        return rows.ToList();
    }

    public Task<int> InsertBinAsync(WarehouseBin bin, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_WarehouseBins_Insert",
            new
            {
                bin.WarehouseId,
                bin.Code,
                bin.Name,
                bin.ZoneCode,
                bin.RackCode,
                bin.ShelfLevel,
                bin.BinPurpose,
                bin.IsActive,
                bin.CreatedAt,
                bin.CreatedBy
            },
            cancellationToken);
}
