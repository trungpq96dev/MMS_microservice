namespace MMS.MasterData.Features.Categories;

public sealed class CategoryService(
    ICategoryRepository catalog,
    IAuditService audit,
    IUnitOfWork uow,
    IDateTimeProvider clock,
    ICacheService cache,
    MasterDataEvents events)
{
    private readonly ICategoryRepository _catalog = catalog;
    private readonly IAuditService _audit = audit;
    private readonly IUnitOfWork _uow = uow;
    private readonly IDateTimeProvider _clock = clock;
    private readonly ICacheService _cache = cache;
    private readonly MasterDataEvents _events = events;

    // ---------------------------------------------------- MaterialCategories

    public async Task<IReadOnlyList<MaterialCategoryDto>> ListCategoriesAsync(CancellationToken cancellationToken = default)
    {
        var items = await _catalog.ListAllCategoriesAsync(cancellationToken);
        return items.Select(ToCategoryDto).ToList();
    }

    public async Task<MaterialCategoryDto> CreateCategoryAsync(
        CreateMaterialCategoryRequest request, CancellationToken cancellationToken = default)
    {
        var code = request.Code.Trim().ToUpperInvariant();
        if (await _catalog.GetCategoryByCodeAsync(code, cancellationToken) is not null)
        {
            throw new BusinessRuleException(ErrorCodes.DuplicateCode, $"Material category code '{code}' already exists.");
        }

        var entity = new MaterialCategory
        {
            Code      = code,
            Name      = request.Name.Trim(),
            IsActive  = true,
            CreatedAt = _clock.UtcNow
        };

        var id = await _uow.ExecuteInTransactionAsync(async ct =>
        {
            var newId = await _catalog.InsertCategoryAsync(entity, ct);
            await _events.ChangedAsync<MaterialCategoryChanged>(newId, ct);

            await _audit.LogAsync(AuditActions.Create, AuditEntityTypes.MaterialCategory, newId,
                newValue: entity, description: $"Created material category {entity.Code}", cancellationToken: ct);
            return newId;
        }, cancellationToken: cancellationToken);

        await _cache.RemoveAsync(CacheKeys.Categories, cancellationToken);
        var created = await _catalog.GetCategoryByIdAsync(id, cancellationToken)
                      ?? throw new NotFoundException(AuditEntityTypes.MaterialCategory, id);
        return ToCategoryDto(created);
    }

    public async Task<MaterialCategoryDto> UpdateCategoryAsync(
        int id, UpdateMaterialCategoryRequest request, CancellationToken cancellationToken = default)
    {
        var existing = await _catalog.GetCategoryByIdAsync(id, cancellationToken)
                       ?? throw new NotFoundException(AuditEntityTypes.MaterialCategory, id);

        var name = request.Name.Trim();

        await _uow.ExecuteInTransactionAsync(async ct =>
        {
            var affected = await _catalog.UpdateCategoryAsync(id, name, request.IsActive, ct);
            await _events.ChangedAsync<MaterialCategoryChanged>(id, ct);

            await _audit.LogAsync(AuditActions.Update, AuditEntityTypes.MaterialCategory, id,
                oldValue: new { existing.Name, existing.IsActive },
                newValue: new { Name = name, request.IsActive },
                description: $"Updated material category {existing.Code}", cancellationToken: ct);
            return affected;
        }, cancellationToken: cancellationToken);

        await _cache.RemoveAsync(CacheKeys.Categories, cancellationToken);
        var updated = await _catalog.GetCategoryByIdAsync(id, cancellationToken)
                      ?? throw new NotFoundException(AuditEntityTypes.MaterialCategory, id);
        return ToCategoryDto(updated);
    }

    private static MaterialCategoryDto ToCategoryDto(MaterialCategory c) => new(
        c.Id, c.Code, c.Name, c.IsActive, c.CreatedAt, c.MaterialCount);
}
