namespace MMS.MasterData.Features.Suppliers;

public sealed class SupplierRepository(
    IUnitOfWork uow)
    : ISupplierRepository
{
    private readonly IUnitOfWork _uow = uow;

    // ------------------------------------------------------------- Suppliers

    public async Task<PagedResult<Supplier>> SearchSuppliersAsync(
        PagedQuery query, SupplierFilter? filter = null, CancellationToken cancellationToken = default)
    {
        var parameters = new
        {
            Code        = filter?.Code,
            Name        = filter?.Name,
            ContactName = filter?.ContactName,
            Email       = filter?.Email,
            Phone       = filter?.Phone,
            IsActive = query.IsActive,
            SortBy   = query.SortBy,
            SortDesc = query.SortDescending,
            Offset   = query.Offset,
            PageSize = query.PageSize
        };

        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_Suppliers_Search", parameters, cancellationToken);

        var total = await grid.ReadSingleAsync<int>();
        var items = (await grid.ReadAsync<Supplier>()).ToList();

        return new PagedResult<Supplier>(items, query.Page, query.PageSize, total);
    }

    public Task<Supplier?> GetSupplierByIdAsync(int id, CancellationToken cancellationToken = default) =>
        _uow.QueryFirstOrDefaultSpAsync<Supplier>("dbo.usp_Suppliers_GetById", new { Id = id }, cancellationToken);

    public Task<Supplier?> GetSupplierByCodeAsync(string code, CancellationToken cancellationToken = default) =>
        _uow.QueryFirstOrDefaultSpAsync<Supplier>("dbo.usp_Suppliers_GetByCode", new { Code = code }, cancellationToken);

    public Task<int> InsertSupplierAsync(Supplier supplier, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Suppliers_Insert",
            new
            {
                supplier.Code,
                supplier.Name,
                supplier.ContactName,
                supplier.Email,
                supplier.Phone,
                supplier.Address,
                supplier.IsActive,
                supplier.CreatedAt,
                supplier.CreatedBy
            },
            cancellationToken);

    public Task<int> UpdateSupplierAsync(Supplier supplier, byte[] rowVersion, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Suppliers_Update",
            new
            {
                supplier.Id,
                supplier.Name,
                supplier.ContactName,
                supplier.Email,
                supplier.Phone,
                supplier.Address,
                supplier.IsActive,
                supplier.UpdatedAt,
                supplier.UpdatedBy,
                RowVersion = rowVersion
            },
            cancellationToken);

    public Task<int> SetSupplierActiveAsync(
        int id, bool isActive, DateTime whenUtc, int? updatedBy, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Suppliers_SetActive",
            new { Id = id, IsActive = isActive, UpdatedAt = whenUtc, UpdatedBy = updatedBy },
            cancellationToken);
}
