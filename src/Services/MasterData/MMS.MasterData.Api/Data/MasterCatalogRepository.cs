namespace MMS.MasterData;

public sealed class MasterCatalogRepository : IMasterCatalogRepository
{
    private readonly IUnitOfWork _uow;

    public MasterCatalogRepository(IUnitOfWork uow) => _uow = uow;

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

    // ---------------------------------------------------- MaterialCategories

    public async Task<IReadOnlyList<MaterialCategory>> ListAllCategoriesAsync(CancellationToken cancellationToken = default) =>
        (await _uow.QuerySpAsync<MaterialCategory>("dbo.usp_MaterialCategories_ListAll", cancellationToken: cancellationToken)).ToList();

    public Task<MaterialCategory?> GetCategoryByIdAsync(int id, CancellationToken cancellationToken = default) =>
        _uow.QueryFirstOrDefaultSpAsync<MaterialCategory>("dbo.usp_MaterialCategories_GetById", new { Id = id }, cancellationToken);

    public Task<MaterialCategory?> GetCategoryByCodeAsync(string code, CancellationToken cancellationToken = default) =>
        _uow.QueryFirstOrDefaultSpAsync<MaterialCategory>("dbo.usp_MaterialCategories_GetByCode", new { Code = code }, cancellationToken);

    public Task<int> InsertCategoryAsync(MaterialCategory category, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_MaterialCategories_Insert",
            new { category.Code, category.Name, category.IsActive, category.CreatedAt },
            cancellationToken);

    public Task<int> UpdateCategoryAsync(int id, string name, bool isActive, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_MaterialCategories_Update",
            new { Id = id, Name = name, IsActive = isActive },
            cancellationToken);

    // -------------------------------------------------------- UnitsOfMeasure

    public async Task<IReadOnlyList<UnitOfMeasure>> ListAllUnitsAsync(CancellationToken cancellationToken = default) =>
        (await _uow.QuerySpAsync<UnitOfMeasure>("dbo.usp_UnitsOfMeasure_ListAll", cancellationToken: cancellationToken)).ToList();

    public Task<UnitOfMeasure?> GetUnitByIdAsync(int id, CancellationToken cancellationToken = default) =>
        _uow.QueryFirstOrDefaultSpAsync<UnitOfMeasure>("dbo.usp_UnitsOfMeasure_GetById", new { Id = id }, cancellationToken);

    public Task<UnitOfMeasure?> GetUnitByCodeAsync(string code, CancellationToken cancellationToken = default) =>
        _uow.QueryFirstOrDefaultSpAsync<UnitOfMeasure>("dbo.usp_UnitsOfMeasure_GetByCode", new { Code = code }, cancellationToken);

    public Task<int> InsertUnitAsync(UnitOfMeasure uom, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_UnitsOfMeasure_Insert",
            new { uom.Code, uom.Name, uom.DecimalPlaces, uom.IsActive },
            cancellationToken);

    public Task<int> UpdateUnitAsync(
        int id, string name, byte decimalPlaces, bool isActive, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_UnitsOfMeasure_Update",
            new { Id = id, Name = name, DecimalPlaces = decimalPlaces, IsActive = isActive },
            cancellationToken);

    // -------------------------------------------------------- ShortageReasons

    public async Task<IReadOnlyList<ShortageReason>> ListAllShortageReasonsAsync(
        CancellationToken cancellationToken = default) =>
        (await _uow.QuerySpAsync<ShortageReason>(
            "dbo.usp_ShortageReasons_ListAll", cancellationToken: cancellationToken)).ToList();

    public async Task<IReadOnlyList<ShortageReason>> ListActiveShortageReasonsAsync(
        string? scope, CancellationToken cancellationToken = default) =>
        (await _uow.QuerySpAsync<ShortageReason>(
            "dbo.usp_ShortageReasons_ListActive", new { Scope = scope }, cancellationToken)).ToList();

    public Task<ShortageReason?> GetShortageReasonByIdAsync(int id, CancellationToken cancellationToken = default) =>
        _uow.QueryFirstOrDefaultSpAsync<ShortageReason>(
            "dbo.usp_ShortageReasons_GetById", new { Id = id }, cancellationToken);

    public Task<ShortageReason?> GetShortageReasonByCodeAsync(string code, CancellationToken cancellationToken = default) =>
        _uow.QueryFirstOrDefaultSpAsync<ShortageReason>(
            "dbo.usp_ShortageReasons_GetByCode", new { Code = code }, cancellationToken);

    public async Task<string> NextShortageReasonCodeAsync(CancellationToken cancellationToken = default) =>
        await _uow.ExecuteScalarSpAsync<string>(
            "dbo.usp_ShortageReasons_NextCode", cancellationToken: cancellationToken) ?? "SR-01";

    public Task<int> InsertShortageReasonAsync(ShortageReason reason, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_ShortageReasons_Insert",
            new { reason.Code, reason.NameEn, reason.NameVi, reason.Scope, reason.SortOrder, reason.IsActive },
            cancellationToken);

    public Task<int> UpdateShortageReasonAsync(
        int id, string nameEn, string nameVi, string scope, int sortOrder, bool isActive,
        CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_ShortageReasons_Update",
            new { Id = id, NameEn = nameEn, NameVi = nameVi, Scope = scope, SortOrder = sortOrder, IsActive = isActive },
            cancellationToken);
}
