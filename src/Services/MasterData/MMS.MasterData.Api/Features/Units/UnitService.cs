namespace MMS.MasterData.Features.Units;

public sealed class UnitService(
    IUnitRepository catalog,
    IAuditService audit,
    IUnitOfWork uow,
    ICacheService cache,
    MasterDataEvents events)
{
    private readonly IUnitRepository _catalog = catalog;
    private readonly IAuditService _audit = audit;
    private readonly IUnitOfWork _uow = uow;
    private readonly ICacheService _cache = cache;
    private readonly MasterDataEvents _events = events;

    // -------------------------------------------------------- UnitsOfMeasure

    public async Task<IReadOnlyList<UnitOfMeasureDto>> ListUnitsAsync(CancellationToken cancellationToken = default)
    {
        var items = await _catalog.ListAllUnitsAsync(cancellationToken);
        return items.Select(ToUnitDto).ToList();
    }

    public async Task<UnitOfMeasureDto> CreateUnitAsync(
        CreateUnitOfMeasureRequest request, CancellationToken cancellationToken = default)
    {
        var code = request.Code.Trim().ToUpperInvariant();
        if (await _catalog.GetUnitByCodeAsync(code, cancellationToken) is not null)
        {
            throw new BusinessRuleException(ErrorCodes.DuplicateCode, $"Unit of measure code '{code}' already exists.");
        }

        var entity = new UnitOfMeasure
        {
            Code          = code,
            Name          = request.Name.Trim(),
            DecimalPlaces = request.DecimalPlaces,
            IsActive      = true
        };

        var id = await _uow.ExecuteInTransactionAsync(async ct =>
        {
            var newId = await _catalog.InsertUnitAsync(entity, ct);
            await _events.ChangedAsync<UnitOfMeasureChanged>(newId, ct);

            await _audit.LogAsync(AuditActions.Create, AuditEntityTypes.UnitOfMeasure, newId,
                newValue: entity, description: $"Created unit of measure {entity.Code}", cancellationToken: ct);
            return newId;
        }, cancellationToken: cancellationToken);

        await _cache.RemoveAsync(CacheKeys.Units, cancellationToken);
        var created = await _catalog.GetUnitByIdAsync(id, cancellationToken)
                      ?? throw new NotFoundException(AuditEntityTypes.UnitOfMeasure, id);
        return ToUnitDto(created);
    }

    public async Task<UnitOfMeasureDto> UpdateUnitAsync(
        int id, UpdateUnitOfMeasureRequest request, CancellationToken cancellationToken = default)
    {
        var existing = await _catalog.GetUnitByIdAsync(id, cancellationToken)
                       ?? throw new NotFoundException(AuditEntityTypes.UnitOfMeasure, id);

        var name = request.Name.Trim();

        await _uow.ExecuteInTransactionAsync(async ct =>
        {
            var affected = await _catalog.UpdateUnitAsync(id, name, request.DecimalPlaces, request.IsActive, ct);
            await _events.ChangedAsync<UnitOfMeasureChanged>(id, ct);

            await _audit.LogAsync(AuditActions.Update, AuditEntityTypes.UnitOfMeasure, id,
                oldValue: new { existing.Name, existing.DecimalPlaces, existing.IsActive },
                newValue: new { Name = name, request.DecimalPlaces, request.IsActive },
                description: $"Updated unit of measure {existing.Code}", cancellationToken: ct);
            return affected;
        }, cancellationToken: cancellationToken);

        await _cache.RemoveAsync(CacheKeys.Units, cancellationToken);
        var updated = await _catalog.GetUnitByIdAsync(id, cancellationToken)
                      ?? throw new NotFoundException(AuditEntityTypes.UnitOfMeasure, id);
        return ToUnitDto(updated);
    }

    private static UnitOfMeasureDto ToUnitDto(UnitOfMeasure u) => new(
        u.Id, u.Code, u.Name, u.DecimalPlaces, u.IsActive, u.MaterialCount);
}
