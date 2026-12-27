namespace MMS.MasterData;

/// <summary>Các danh mục nhỏ dùng để đổ dropdown; đọc nhiều, ghi hiếm.</summary>
public interface ILookupRepository
{
    Task<IReadOnlyList<MaterialCategory>> GetCategoriesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<UnitOfMeasure>> GetUnitsOfMeasureAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Supplier>> GetSuppliersAsync(CancellationToken cancellationToken = default);


    Task<IReadOnlyDictionary<string, string>> GetSystemConfigAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Một khóa cấu hình. Dùng ở đường chạy nóng như mỗi lần quét, nơi kéo cả
    /// bảng cấu hình về chỉ để đọc một con số là lãng phí.
    /// </summary>
    Task<string?> GetSystemConfigValueAsync(string key, CancellationToken cancellationToken = default);
}
