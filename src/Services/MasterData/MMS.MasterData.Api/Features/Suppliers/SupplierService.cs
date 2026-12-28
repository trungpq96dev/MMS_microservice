namespace MMS.MasterData.Features.Suppliers;

public sealed class SupplierService(
    ISupplierRepository catalog,
    IAuditService audit,
    IUnitOfWork uow,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    ICacheService cache,
    MasterDataEvents events)
{
    private readonly ISupplierRepository _catalog = catalog;
    private readonly IAuditService _audit = audit;
    private readonly IUnitOfWork _uow = uow;
    private readonly ICurrentUser _currentUser = currentUser;
    private readonly IDateTimeProvider _clock = clock;
    private readonly ICacheService _cache = cache;
    private readonly MasterDataEvents _events = events;

    // ------------------------------------------------------------- Suppliers

    public async Task<PagedResult<SupplierDto>> SearchSuppliersAsync(
        PagedQuery query, SupplierFilter? filter = null, CancellationToken cancellationToken = default)
    {
        var page = await _catalog.SearchSuppliersAsync(query, filter, cancellationToken);
        return new PagedResult<SupplierDto>(
            page.Items.Select(ToSupplierDto).ToList(), page.Page, page.PageSize, page.TotalCount);
    }

    public async Task<SupplierDto> GetSupplierAsync(int id, CancellationToken cancellationToken = default)
    {
        var s = await _catalog.GetSupplierByIdAsync(id, cancellationToken)
                ?? throw new NotFoundException(AuditEntityTypes.Supplier, id);
        return ToSupplierDto(s);
    }

    public async Task<SupplierDto> CreateSupplierAsync(
        CreateSupplierRequest request, CancellationToken cancellationToken = default)
    {
        var code = request.Code.Trim().ToUpperInvariant();
        if (await _catalog.GetSupplierByCodeAsync(code, cancellationToken) is not null)
        {
            throw new BusinessRuleException(ErrorCodes.DuplicateCode, $"Supplier code '{code}' already exists.");
        }

        var entity = new Supplier
        {
            Code        = code,
            Name        = request.Name.Trim(),
            ContactName = TrimOrNull(request.ContactName),
            Email       = TrimOrNull(request.Email),
            Phone       = TrimOrNull(request.Phone),
            Address     = TrimOrNull(request.Address),
            IsActive    = true,
            CreatedAt   = _clock.UtcNow,
            CreatedBy   = _currentUser.UserId
        };

        var id = await _uow.ExecuteInTransactionAsync(async ct =>
        {
            var newId = await _catalog.InsertSupplierAsync(entity, ct);
            await _events.ChangedAsync<SupplierChanged>(newId, ct);

            await _audit.LogAsync(AuditActions.Create, AuditEntityTypes.Supplier, newId,
                newValue: entity, description: $"Created supplier {entity.Code}", cancellationToken: ct);
            return newId;
        }, cancellationToken: cancellationToken);

        await _cache.RemoveAsync(CacheKeys.Suppliers, cancellationToken);
        return await GetSupplierAsync(id, cancellationToken);
    }

    public async Task<SupplierDto> UpdateSupplierAsync(
        int id, UpdateSupplierRequest request, CancellationToken cancellationToken = default)
    {
        var existing = await _catalog.GetSupplierByIdAsync(id, cancellationToken)
                       ?? throw new NotFoundException(AuditEntityTypes.Supplier, id);

        var rowVersion = RowVersionCodec.Decode(request.RowVersion);

        var updated = new Supplier
        {
            Id          = id,
            Code        = existing.Code,
            Name        = request.Name.Trim(),
            ContactName = TrimOrNull(request.ContactName),
            Email       = TrimOrNull(request.Email),
            Phone       = TrimOrNull(request.Phone),
            Address     = TrimOrNull(request.Address),
            IsActive    = request.IsActive,
            UpdatedAt   = _clock.UtcNow,
            UpdatedBy   = _currentUser.UserId
        };

        await _uow.ExecuteInTransactionAsync(async ct =>
        {
            var affected = await _catalog.UpdateSupplierAsync(updated, rowVersion, ct);
            if (affected == 0)
            {
                throw new ConflictException(ErrorCodes.ConcurrencyConflict,
                    "This supplier was updated by another user. Please refresh the data and try again.");
            }

            await _events.ChangedAsync<SupplierChanged>(id, ct);

            await _audit.LogAsync(AuditActions.Update, AuditEntityTypes.Supplier, id,
                oldValue: existing, newValue: updated,
                description: $"Updated supplier {existing.Code}", cancellationToken: ct);
            return affected;
        }, cancellationToken: cancellationToken);

        await _cache.RemoveAsync(CacheKeys.Suppliers, cancellationToken);
        return await GetSupplierAsync(id, cancellationToken);
    }

    public async Task SetSupplierActiveAsync(int id, bool isActive, CancellationToken cancellationToken = default)
    {
        var existing = await _catalog.GetSupplierByIdAsync(id, cancellationToken)
                       ?? throw new NotFoundException(AuditEntityTypes.Supplier, id);

        if (existing.IsActive == isActive)
        {
            return;
        }

        await _uow.ExecuteInTransactionAsync(async ct =>
        {
            var affected = await _catalog.SetSupplierActiveAsync(
                id, isActive, _clock.UtcNow, _currentUser.UserId, ct);

            if (affected > 0)
            {
                await _events.ChangedAsync<SupplierChanged>(id, ct);

                await _audit.LogAsync(
                    isActive ? AuditActions.Activate : AuditActions.Deactivate,
                    AuditEntityTypes.Supplier,
                    id,
                    description: isActive
                        ? $"Activated supplier {existing.Code}"
                        : $"Deactivated supplier {existing.Code}",
                    cancellationToken: ct);
            }
            return affected;
        }, cancellationToken: cancellationToken);

        await _cache.RemoveAsync(CacheKeys.Suppliers, cancellationToken);
    }

    // --------------------------------------------------------------- Helpers

    private static string? TrimOrNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static SupplierDto ToSupplierDto(Supplier s) => new(
        s.Id, s.Code, s.Name, s.ContactName, s.Email, s.Phone, s.Address,
        s.IsActive, s.CreatedAt, RowVersionCodec.Encode(s.RowVersion));
}
