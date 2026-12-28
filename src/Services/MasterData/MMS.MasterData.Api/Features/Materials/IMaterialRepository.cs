namespace MMS.MasterData.Features.Materials;

public interface IMaterialRepository
{
    Task<PagedResult<Material>> SearchAsync(
        PagedQuery query,
        int? categoryId,
        int? warehouseId,
        int? supplierId = null,
        bool? allowSizeRounding = null,
        string? materialRoutingType = null,
        string? materialCode = null,
        string? materialName = null,
        bool? onlyValid = null,
        CancellationToken cancellationToken = default);

    Task<Material?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    Task<Material?> GetByCodeAsync(string materialCode, CancellationToken cancellationToken = default);

    Task<int> InsertAsync(Material material, CancellationToken cancellationToken = default);

    /// <summary>Cập nhật theo optimistic concurrency; trả về số dòng bị ảnh hưởng (QĐ-03).</summary>
    Task<int> UpdateAsync(Material material, byte[] rowVersion, CancellationToken cancellationToken = default);

    Task<int> SetActiveAsync(int id, bool isActive, int updatedBy, DateTime whenUtc, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MaterialUomConversionDto>> GetUomConversionsAsync(
        int materialId, CancellationToken cancellationToken = default);

    Task<int> UpsertUomConversionAsync(
        int materialId, int fromUomId, int toUomId, decimal conversionFactor, bool isDefaultPurchaseUom,
        int? createdBy, CancellationToken cancellationToken = default);

    Task<int> DeleteUomConversionAsync(
        int id, int materialId, CancellationToken cancellationToken = default);
}
