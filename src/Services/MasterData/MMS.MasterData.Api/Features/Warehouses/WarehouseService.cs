using Microsoft.Extensions.Options;

namespace MMS.MasterData.Features.Warehouses;

public sealed class WarehouseService(
    IWarehouseRepository warehouses,
    IAuditService audit,
    IUnitOfWork uow,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    ICacheService cache,
    IOptions<RedisOptions> redisOptions,
    MasterDataEvents events)
{
    private readonly IWarehouseRepository _warehouses = warehouses;
    private readonly IAuditService _audit = audit;
    private readonly IUnitOfWork _uow = uow;
    private readonly ICurrentUser _currentUser = currentUser;
    private readonly IDateTimeProvider _clock = clock;
    private readonly ICacheService _cache = cache;
    private readonly TimeSpan _cacheTtl = TimeSpan.FromSeconds(Math.Max(10, redisOptions.Value.DefaultTtlSeconds));
    private readonly MasterDataEvents _events = events;

    // ------------------------------------------------------------- Warehouses

    public async Task<PagedResult<WarehouseDto>> SearchWarehousesAsync(
        PagedQuery query, CancellationToken cancellationToken = default)
    {
        var page = await _warehouses.SearchAsync(query, cancellationToken);
        return new PagedResult<WarehouseDto>(
            page.Items.Select(ToDto).ToList(), page.Page, page.PageSize, page.TotalCount);
    }

    public Task<WarehouseDto> GetWarehouseAsync(int id, CancellationToken cancellationToken = default) =>
        _cache.GetOrCreateAsync(
            CacheKeys.Warehouse(id),
            _cacheTtl,
            async ct =>
            {
                var w = await _warehouses.GetByIdAsync(id, ct)
                        ?? throw new NotFoundException(AuditEntityTypes.Warehouse, id);
                return ToDto(w);
            },
            cancellationToken);

    public async Task<WarehouseDto> CreateWarehouseAsync(
        CreateWarehouseRequest request, CancellationToken cancellationToken = default)
    {
        ValidateWarehouseType(request.WarehouseType);

        var code = request.Code.Trim().ToUpperInvariant();

        if (await _warehouses.GetByCodeAsync(code, cancellationToken) is not null)
        {
            throw new BusinessRuleException(ErrorCodes.DuplicateCode, $"Warehouse code '{code}' already exists.");
        }

        var entity = new Warehouse
        {
            Code          = code,
            Name          = request.Name.Trim(),
            WarehouseType = request.WarehouseType,
            Description   = request.Description?.Trim(),
            IsActive      = true,
            CreatedAt     = _clock.UtcNow,
            CreatedBy     = _currentUser.UserId
        };

        var id = await _uow.ExecuteInTransactionAsync(async ct =>
        {
            var newId = await _warehouses.InsertAsync(entity, ct);
            await _events.ChangedAsync<WarehouseChanged>(newId, ct);
            await _audit.LogAsync(AuditActions.Create, AuditEntityTypes.Warehouse, newId,
                newValue: entity, description: $"Created warehouse {entity.Code}", cancellationToken: ct);
            return newId;
        }, cancellationToken: cancellationToken);

        return await GetWarehouseAsync(id, cancellationToken);
    }

    public async Task<WarehouseDto> UpdateWarehouseAsync(
        int id, UpdateWarehouseRequest request, CancellationToken cancellationToken = default)
    {
        ValidateWarehouseType(request.WarehouseType);

        var existing = await _warehouses.GetByIdAsync(id, cancellationToken)
                       ?? throw new NotFoundException(AuditEntityTypes.Warehouse, id);

        var rowVersion = RowVersionCodec.Decode(request.RowVersion);

        var updated = new Warehouse
        {
            Id            = id,
            Code          = existing.Code,
            Name          = request.Name.Trim(),
            WarehouseType = request.WarehouseType,
            Description   = request.Description?.Trim(),
            IsActive      = request.IsActive,
            UpdatedAt     = _clock.UtcNow,
            UpdatedBy     = _currentUser.UserId
        };

        await _uow.ExecuteInTransactionAsync(async ct =>
        {
            var affected = await _warehouses.UpdateAsync(updated, rowVersion, ct);
            if (affected == 0)
            {
                throw new ConflictException(ErrorCodes.ConcurrencyConflict,
                    "This warehouse was updated by another user. Please refresh the data and try again.");
            }

            await _events.ChangedAsync<WarehouseChanged>(id, ct);

            await _audit.LogAsync(AuditActions.Update, AuditEntityTypes.Warehouse, id,
                oldValue: existing, newValue: updated,
                description: $"Updated warehouse {existing.Code}", cancellationToken: ct);
            return affected;
        }, cancellationToken: cancellationToken);

        await _cache.RemoveAsync(CacheKeys.Warehouse(id), cancellationToken);
        return await GetWarehouseAsync(id, cancellationToken);
    }

    public async Task<IReadOnlyList<WarehouseBinDto>> GetBinsAsync(
        int warehouseId, CancellationToken cancellationToken = default)
    {
        _ = await _warehouses.GetByIdAsync(warehouseId, cancellationToken)
            ?? throw new NotFoundException(AuditEntityTypes.Warehouse, warehouseId);

        var bins = await _warehouses.GetBinsAsync(warehouseId, cancellationToken);

        return bins
            .Select(b => new WarehouseBinDto(
                b.Id, b.WarehouseId, b.WarehouseCode, b.Code, b.Name, b.IsActive,
                b.ZoneCode, b.RackCode, b.ShelfLevel, b.BinPurpose))
            .ToList();
    }

    public async Task<WarehouseBinDto> CreateBinAsync(
        int warehouseId, CreateWarehouseBinRequest request, CancellationToken cancellationToken = default)
    {
        var warehouse = await _warehouses.GetByIdAsync(warehouseId, cancellationToken)
                        ?? throw new NotFoundException(AuditEntityTypes.Warehouse, warehouseId);

        var code     = request.Code.Trim().ToUpperInvariant();
        var existing = await _warehouses.GetBinsAsync(warehouseId, cancellationToken);

        if (existing.Any(b => string.Equals(b.Code, code, StringComparison.OrdinalIgnoreCase)))
        {
            throw new BusinessRuleException(
                ErrorCodes.DuplicateCode,
                $"Warehouse {warehouse.Code} already has bin '{code}'.");
        }

        var purpose = string.IsNullOrWhiteSpace(request.BinPurpose) ? "Storage" : request.BinPurpose.Trim();
        var allowedPurposes = new[] { "Storage", "Receiving", "Quarantine", "NG_Scrap", "Dispatch" };
        if (!allowedPurposes.Contains(purpose, StringComparer.OrdinalIgnoreCase))
        {
            throw new BusinessRuleException(
                ErrorCodes.ValidationFailed,
                $"Invalid bin purpose '{purpose}'. Allowed: {string.Join(", ", allowedPurposes)}.");
        }

        var entity = new WarehouseBin
        {
            WarehouseId = warehouseId,
            Code        = code,
            Name        = request.Name?.Trim(),
            ZoneCode    = string.IsNullOrWhiteSpace(request.ZoneCode) ? "Z-MAIN" : request.ZoneCode.Trim().ToUpperInvariant(),
            RackCode    = string.IsNullOrWhiteSpace(request.RackCode) ? null : request.RackCode.Trim().ToUpperInvariant(),
            ShelfLevel  = string.IsNullOrWhiteSpace(request.ShelfLevel) ? null : request.ShelfLevel.Trim().ToUpperInvariant(),
            BinPurpose  = allowedPurposes.First(p => string.Equals(p, purpose, StringComparison.OrdinalIgnoreCase)),
            IsActive    = true,
            CreatedAt   = _clock.UtcNow,
            CreatedBy   = _currentUser.UserId
        };

        var id = await _uow.ExecuteInTransactionAsync(async ct =>
        {
            var newId = await _warehouses.InsertBinAsync(entity, ct);
            await _events.ChangedAsync<WarehouseBinChanged>(newId, ct);
            await _audit.LogAsync(AuditActions.Create, AuditEntityTypes.WarehouseBin, newId,
                newValue: entity, description: $"Created bin {code} in warehouse {warehouse.Code}",
                cancellationToken: ct);
            return newId;
        }, cancellationToken: cancellationToken);

        return new WarehouseBinDto(id, warehouseId, warehouse.Code, entity.Code, entity.Name, true);
    }

    private static void ValidateWarehouseType(string warehouseType)
    {
        if (!WarehouseTypes.All.Contains(warehouseType))
        {
            throw new BusinessRuleException(
                ErrorCodes.ValidationFailed,
                $"Invalid warehouse type '{warehouseType}'. Allowed values: {string.Join(", ", WarehouseTypes.All)}.");
        }
    }

    private static DepartmentDto ToDto(Department d) => new(
        d.Id, d.Code, d.Name, d.ManagerUserId, d.ManagerUserName, d.IsActive,
        RowVersionCodec.Encode(d.RowVersion));

    private static WarehouseDto ToDto(Warehouse w) => new(
        w.Id, w.Code, w.Name, w.WarehouseType, w.Description, w.IsActive,
        RowVersionCodec.Encode(w.RowVersion));
}
