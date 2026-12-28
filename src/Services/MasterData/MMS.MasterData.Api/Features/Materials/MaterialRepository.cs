namespace MMS.MasterData.Features.Materials;

public sealed class MaterialRepository : IMaterialRepository
{
    private readonly IUnitOfWork _uow;

    public MaterialRepository(IUnitOfWork uow) => _uow = uow;

    public async Task<PagedResult<Material>> SearchAsync(
        PagedQuery query, int? categoryId, int? warehouseId, int? supplierId = null, bool? allowSizeRounding = null, string? materialRoutingType = null, string? materialCode = null, string? materialName = null, bool? onlyValid = null, CancellationToken cancellationToken = default)
    {
        var parameters = new
        {
            MaterialCode        = materialCode,
            MaterialName        = materialName,
            IsActive            = query.IsActive,
            OnlyValid           = onlyValid,
            CategoryId          = categoryId,
            WarehouseId         = warehouseId,
            SupplierId          = supplierId,
            AllowSizeRounding   = allowSizeRounding,
            MaterialRoutingType = materialRoutingType,
            SortBy              = query.SortBy,
            SortDesc            = query.SortDescending,
            Offset              = query.Offset,
            PageSize            = query.PageSize
        };

        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_Materials_Search", parameters, cancellationToken);

        var total = await grid.ReadSingleAsync<int>();
        var items = (await grid.ReadAsync<Material>()).ToList();

        return new PagedResult<Material>(items, query.Page, query.PageSize, total);
    }

    public Task<Material?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
        _uow.QueryFirstOrDefaultSpAsync<Material>(
            "dbo.usp_Materials_GetById", new { Id = id }, cancellationToken);

    public Task<Material?> GetByCodeAsync(string materialCode, CancellationToken cancellationToken = default) =>
        _uow.QueryFirstOrDefaultSpAsync<Material>(
            "dbo.usp_Materials_GetByCode", new { MaterialCode = materialCode }, cancellationToken);

    public Task<int> InsertAsync(Material material, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Materials_Insert",
            new
            {
                material.MaterialCode,
                material.MaterialName,
                material.Description,
                material.CategoryId,
                material.UomId,
                material.SupplierId,
                material.DefaultWarehouseId,
                material.DestinationWarehouseId,
                material.DefaultBinId,
                material.ExpiryDate,
                material.MaterialRoutingType,
                material.BudgetRequired,
                material.PackingRequired,
                material.MasterMaterialSize,
                material.AllowSizeRounding,
                material.FIFORequired,
                material.StandardPrice,
                material.MinStockLevel,
                material.IsActive,
                material.CreatedAt,
                material.CreatedBy
            },
            cancellationToken);

    /// <summary>
    /// Optimistic concurrency: chỉ cập nhật khi RowVersion chưa đổi.
    /// Trả 0 nghĩa là người khác đã sửa trước -> service ném 409 (QĐ-03).
    /// </summary>
    public Task<int> UpdateAsync(Material material, byte[] rowVersion, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Materials_Update",
            new
            {
                material.Id,
                material.MaterialName,
                material.Description,
                material.CategoryId,
                material.UomId,
                material.SupplierId,
                material.DefaultWarehouseId,
                material.DestinationWarehouseId,
                material.DefaultBinId,
                material.ExpiryDate,
                material.MaterialRoutingType,
                material.BudgetRequired,
                material.PackingRequired,
                material.MasterMaterialSize,
                material.AllowSizeRounding,
                material.FIFORequired,
                material.StandardPrice,
                material.MinStockLevel,
                material.IsActive,
                material.UpdatedAt,
                material.UpdatedBy,
                RowVersion = rowVersion
            },
            cancellationToken);

    public Task<int> SetActiveAsync(
        int id, bool isActive, int updatedBy, DateTime whenUtc, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Materials_SetActive",
            new { Id = id, IsActive = isActive, UpdatedBy = updatedBy, WhenUtc = whenUtc },
            cancellationToken);

    public async Task<IReadOnlyList<MaterialUomConversionDto>> GetUomConversionsAsync(
        int materialId, CancellationToken cancellationToken = default)
    {
        var rows = await _uow.QuerySpAsync<MaterialUomConversionDto>(
            "dbo.usp_MaterialUomConversions_GetByMaterial",
            new { MaterialId = materialId },
            cancellationToken);
        return rows.ToList();
    }

    public Task<int> UpsertUomConversionAsync(
        int materialId, int fromUomId, int toUomId, decimal conversionFactor, bool isDefaultPurchaseUom,
        int? createdBy, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_MaterialUomConversions_Upsert",
            new
            {
                MaterialId = materialId,
                FromUomId = fromUomId,
                ToUomId = toUomId,
                ConversionFactor = conversionFactor,
                IsDefaultPurchaseUom = isDefaultPurchaseUom,
                CreatedBy = createdBy
            },
            cancellationToken);

    public Task<int> DeleteUomConversionAsync(
        int id, int materialId, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_MaterialUomConversions_Delete",
            new { Id = id, MaterialId = materialId },
            cancellationToken);
}
