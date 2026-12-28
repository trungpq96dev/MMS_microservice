namespace MMS.MasterData.Features.Lookups;

/// <summary>Các danh mục nhỏ dùng để đổ dropdown; đọc nhiều, ghi hiếm.</summary>
public interface ILookupRepository
{
    Task<IReadOnlyList<MaterialCategory>> GetCategoriesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<UnitOfMeasure>> GetUnitsOfMeasureAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Supplier>> GetSuppliersAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<string, string>> GetSystemConfigAsync(CancellationToken cancellationToken = default);
}
