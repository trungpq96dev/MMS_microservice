using Microsoft.Extensions.Options;

namespace MMS.MasterData;

/// <summary>Phòng ban, kho và vị trí trong kho (spec 2.1, 3.3).</summary>
public sealed class OrganizationService
{
    private readonly IDepartmentRepository _departments;
    private readonly IWarehouseRepository  _warehouses;
    private readonly IAuditService         _audit;
    private readonly IUnitOfWork           _uow;
    private readonly ICurrentUser          _currentUser;
    private readonly IDateTimeProvider     _clock;
    private readonly ICacheService         _cache;
    private readonly TimeSpan              _cacheTtl;
    private readonly MasterDataEvents      _events;
    private readonly IUserReplicaRepository _users;

    public OrganizationService(
        IDepartmentRepository departments,
        IWarehouseRepository warehouses,
        IAuditService audit,
        IUnitOfWork uow,
        ICurrentUser currentUser,
        IDateTimeProvider clock,
        ICacheService cache,
        IOptions<RedisOptions> redisOptions,
        MasterDataEvents events,
        IUserReplicaRepository users)
    {
        _events      = events;
        _users       = users;
        _departments = departments;
        _warehouses  = warehouses;
        _audit       = audit;
        _uow         = uow;
        _currentUser = currentUser;
        _clock       = clock;
        _cache       = cache;
        _cacheTtl    = TimeSpan.FromSeconds(Math.Max(10, redisOptions.Value.DefaultTtlSeconds));
    }

    // ------------------------------------------------------------ Departments

    public async Task<PagedResult<DepartmentDto>> SearchDepartmentsAsync(
        PagedQuery query, CancellationToken cancellationToken = default)
    {
        var page = await _departments.SearchAsync(query, cancellationToken);
        return new PagedResult<DepartmentDto>(
            page.Items.Select(ToDto).ToList(), page.Page, page.PageSize, page.TotalCount);
    }

    public Task<DepartmentDto> GetDepartmentAsync(int id, CancellationToken cancellationToken = default) =>
        _cache.GetOrCreateAsync(
            CacheKeys.Department(id),
            _cacheTtl,
            async ct =>
            {
                var d = await _departments.GetByIdAsync(id, ct)
                        ?? throw new NotFoundException(AuditEntityTypes.Department, id);
                return ToDto(d);
            },
            cancellationToken);

    public async Task<DepartmentDto> CreateDepartmentAsync(
        CreateDepartmentRequest request, CancellationToken cancellationToken = default)
    {
        var code = request.Code.Trim().ToUpperInvariant();

        if (await _departments.GetByCodeAsync(code, cancellationToken) is not null)
        {
            throw new BusinessRuleException(ErrorCodes.DuplicateCode, $"Department code '{code}' already exists.");
        }

        await EnsureManagerExistsAsync(request.ManagerUserId, cancellationToken);

        var entity = new Department
        {
            Code          = code,
            Name          = request.Name.Trim(),
            ManagerUserId = request.ManagerUserId,
            IsActive      = true,
            CreatedAt     = _clock.UtcNow,
            CreatedBy     = _currentUser.UserId
        };

        var id = await _uow.ExecuteInTransactionAsync(async ct =>
        {
            var newId = await _departments.InsertAsync(entity, ct);
            await _events.ChangedAsync<DepartmentChanged>(newId, ct);
            await _audit.LogAsync(AuditActions.Create, AuditEntityTypes.Department, newId,
                newValue: entity, description: $"Created department {entity.Code}", cancellationToken: ct);
            return newId;
        }, cancellationToken: cancellationToken);

        return await GetDepartmentAsync(id, cancellationToken);
    }

    public async Task<DepartmentDto> UpdateDepartmentAsync(
        int id, UpdateDepartmentRequest request, CancellationToken cancellationToken = default)
    {
        var existing = await _departments.GetByIdAsync(id, cancellationToken)
                       ?? throw new NotFoundException(AuditEntityTypes.Department, id);

        var rowVersion = RowVersionCodec.Decode(request.RowVersion);

        await EnsureManagerExistsAsync(request.ManagerUserId, cancellationToken);

        var updated = new Department
        {
            Id            = id,
            Code          = existing.Code,
            Name          = request.Name.Trim(),
            ManagerUserId = request.ManagerUserId,
            IsActive      = request.IsActive,
            UpdatedAt     = _clock.UtcNow,
            UpdatedBy     = _currentUser.UserId
        };

        await _uow.ExecuteInTransactionAsync(async ct =>
        {
            var affected = await _departments.UpdateAsync(updated, rowVersion, ct);
            if (affected == 0)
            {
                throw new ConflictException(ErrorCodes.ConcurrencyConflict,
                    "This department was updated by another user. Please refresh the data and try again.");
            }

            await _events.ChangedAsync<DepartmentChanged>(id, ct);

            await _audit.LogAsync(AuditActions.Update, AuditEntityTypes.Department, id,
                oldValue: existing, newValue: updated,
                description: $"Updated department {existing.Code}", cancellationToken: ct);
            return affected;
        }, cancellationToken: cancellationToken);

        await _cache.RemoveAsync(CacheKeys.Department(id), cancellationToken);
        return await GetDepartmentAsync(id, cancellationToken);
    }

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

    /// <summary>Thay cho FK sang Users, giờ nằm ở database của Identity.</summary>
    private async Task EnsureManagerExistsAsync(int? managerUserId, CancellationToken ct)
    {
        if (managerUserId is { } id && !await _users.ExistsAsync(id, ct))
        {
            throw new BusinessRuleException(ErrorCodes.ValidationFailed, $"Manager user #{id} was not found.");
        }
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
