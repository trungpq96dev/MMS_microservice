namespace MMS.Warehousing;

public sealed class PackageRepository : IPackageRepository
{
    private readonly IUnitOfWork _uow;

    public PackageRepository(IUnitOfWork uow) => _uow = uow;

    public async Task<PagedResult<Package>> SearchAsync(
        PagedQuery query, int? materialId, int? warehouseId, string? status, CancellationToken ct = default)
    {
        var args = new
        {
            MaterialId  = materialId,
            WarehouseId = warehouseId,
            Status      = status,
            Search      = query.Search,
            SortBy      = query.SortBy,
            SortDesc    = query.SortDescending,
            Offset      = query.Offset,
            PageSize    = query.PageSize,
        };

        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_Packages_Search", args, ct);

        var total = await grid.ReadSingleAsync<int>();
        var items = (await grid.ReadAsync<Package>()).ToList();

        return new PagedResult<Package>(items, query.Page, query.PageSize, total);
    }

    public Task<Package?> GetByIdAsync(int id, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<Package>(
            "dbo.usp_Packages_GetById", new { Id = id }, ct);

    public Task<Package?> GetByNumberAsync(string packageNumber, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<Package>(
            "dbo.usp_Packages_GetByNumber", new { PackageNumber = packageNumber }, ct);

    public Task<Package?> GetByNumberForUpdateAsync(string packageNumber, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<Package>(
            "dbo.usp_Packages_GetByNumberForUpdate", new { PackageNumber = packageNumber }, ct);

    public Task<int> ChangeStatusAsync(
        int packageId, string fromStatus, string toStatus, DateTime? issuedAt,
        decimal? expectedQuantity = null, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Packages_ChangeStatus",
            new
            {
                PackageId        = packageId,
                FromStatus       = fromStatus,
                ToStatus         = toStatus,
                IssuedAt         = issuedAt,
                ExpectedQuantity = expectedQuantity,
            }, ct);

    public async Task LockAsync(IEnumerable<int> packageIds, CancellationToken ct = default)
    {
        foreach (var id in packageIds.Distinct().Order())
        {
            await _uow.ExecuteScalarAsync<int?>("SELECT Id FROM dbo.Packages WITH (UPDLOCK, ROWLOCK) WHERE Id = @id;", new { id }, ct);
        }
    }

    public Task<int> ReduceQuantityAsync(
        int packageId, decimal expectedQuantity, decimal amount, DateTime now, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Packages_ReduceQuantity",
            new { PackageId = packageId, ExpectedQuantity = expectedQuantity, Amount = amount, Now = now }, ct);

    public async Task<IReadOnlyList<Package>> GetAvailableByLotAsync(int lotId, CancellationToken ct = default) =>
        [.. await _uow.QuerySpAsync<Package>(
            "dbo.usp_Packages_GetAvailableByLot", new { LotId = lotId }, ct)];

    public Task<int> SetExpectedQuantityAsync(
        int packageId, decimal expectedQuantity, decimal newQuantity, DateTime now,
        CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Packages_SetExpectedQuantity",
            new
            {
                PackageId        = packageId,
                ExpectedQuantity = expectedQuantity,
                NewQuantity      = newQuantity,
                Now              = now,
            }, ct);

    public async Task<IReadOnlyList<Package>> GetAvailableForTransferAsync(
        int materialId, int warehouseId, CancellationToken ct = default) =>
        [.. await _uow.QuerySpAsync<Package>(
            "dbo.usp_Packages_GetAvailableForTransfer",
            new { MaterialId = materialId, WarehouseId = warehouseId }, ct)];
}
