namespace MMS.MasterData;

/// <summary>CRUD cho các danh mục Master Data: Nhà cung cấp, Nhóm vật tư, Đơn vị tính.</summary>
public interface IMasterCatalogRepository
{
    // --- Suppliers ---
    Task<PagedResult<Supplier>> SearchSuppliersAsync(
        PagedQuery query, SupplierFilter? filter = null, CancellationToken cancellationToken = default);
    Task<Supplier?> GetSupplierByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<Supplier?> GetSupplierByCodeAsync(string code, CancellationToken cancellationToken = default);
    Task<int> InsertSupplierAsync(Supplier supplier, CancellationToken cancellationToken = default);
    Task<int> UpdateSupplierAsync(Supplier supplier, byte[] rowVersion, CancellationToken cancellationToken = default);
    Task<int> SetSupplierActiveAsync(int id, bool isActive, DateTime whenUtc, int? updatedBy, CancellationToken cancellationToken = default);

    // --- MaterialCategories ---
    Task<IReadOnlyList<MaterialCategory>> ListAllCategoriesAsync(CancellationToken cancellationToken = default);
    Task<MaterialCategory?> GetCategoryByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<MaterialCategory?> GetCategoryByCodeAsync(string code, CancellationToken cancellationToken = default);
    Task<int> InsertCategoryAsync(MaterialCategory category, CancellationToken cancellationToken = default);
    Task<int> UpdateCategoryAsync(int id, string name, bool isActive, CancellationToken cancellationToken = default);

    // --- UnitsOfMeasure ---
    Task<IReadOnlyList<UnitOfMeasure>> ListAllUnitsAsync(CancellationToken cancellationToken = default);
    Task<UnitOfMeasure?> GetUnitByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<UnitOfMeasure?> GetUnitByCodeAsync(string code, CancellationToken cancellationToken = default);
    Task<int> InsertUnitAsync(UnitOfMeasure uom, CancellationToken cancellationToken = default);
    Task<int> UpdateUnitAsync(int id, string name, byte decimalPlaces, bool isActive, CancellationToken cancellationToken = default);

    // --- ShortageReasons (master lý do thiếu hàng, dùng cho Picking & Receiving) ---
    Task<IReadOnlyList<ShortageReason>> ListAllShortageReasonsAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ShortageReason>> ListActiveShortageReasonsAsync(string? scope, CancellationToken cancellationToken = default);
    Task<ShortageReason?> GetShortageReasonByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<ShortageReason?> GetShortageReasonByCodeAsync(string code, CancellationToken cancellationToken = default);
    Task<string> NextShortageReasonCodeAsync(CancellationToken cancellationToken = default);
    Task<int> InsertShortageReasonAsync(ShortageReason reason, CancellationToken cancellationToken = default);
    Task<int> UpdateShortageReasonAsync(int id, string nameEn, string nameVi, string scope, int sortOrder, bool isActive, CancellationToken cancellationToken = default);
}
