namespace MMS.MasterData.Features.Categories;

public interface ICategoryRepository
{

    // --- MaterialCategories ---
    Task<IReadOnlyList<MaterialCategory>> ListAllCategoriesAsync(CancellationToken cancellationToken = default);
    Task<MaterialCategory?> GetCategoryByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<MaterialCategory?> GetCategoryByCodeAsync(string code, CancellationToken cancellationToken = default);
    Task<int> InsertCategoryAsync(MaterialCategory category, CancellationToken cancellationToken = default);
    Task<int> UpdateCategoryAsync(int id, string name, bool isActive, CancellationToken cancellationToken = default);
}
