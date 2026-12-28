namespace MMS.MasterData.Features.Categories;

public sealed class CategoryRepository(
    IUnitOfWork uow)
    : ICategoryRepository
{
    private readonly IUnitOfWork _uow = uow;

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
}
