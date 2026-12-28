using Microsoft.Extensions.Options;

namespace MMS.MasterData.Features.Materials;

/// <summary>
/// Nghiệp vụ vật tư (spec 3). Kiểm tra quy tắc ở Backend, ghi audit cho mọi
/// thay đổi master data (spec 13.2).
/// </summary>
public sealed class MaterialService
{
    private static readonly IReadOnlyDictionary<string, string> SortColumns =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["materialCode"]  = "m.MaterialCode",
            ["materialName"]  = "m.MaterialName",
            ["categoryName"]  = "c.Name",
            ["supplierName"]      = "sup.Name",
            ["allowSizeRounding"]   = "m.AllowSizeRounding",
            ["materialRoutingType"] = "m.MaterialRoutingType",
            ["expiryDate"]          = "m.ExpiryDate",
            ["standardPrice"]       = "m.StandardPrice",
            ["createdAt"]     = "m.CreatedAt"
        };

    private readonly IMaterialRepository      _materials;
    private readonly ISupplierRepository _catalog;
    private readonly IWarehouseRepository     _warehouses;
    private readonly IAuditService            _audit;
    private readonly IUnitOfWork              _uow;
    private readonly ICurrentUser             _currentUser;
    private readonly IDateTimeProvider        _clock;
    private readonly ICacheService            _cache;
    private readonly MasterDataEvents         _events;
    private readonly TimeSpan                 _cacheTtl;

    public MaterialService(
        IMaterialRepository materials,
        ISupplierRepository catalog,
        IWarehouseRepository warehouses,
        IAuditService audit,
        IUnitOfWork uow,
        ICurrentUser currentUser,
        IDateTimeProvider clock,
        ICacheService cache,
        IOptions<RedisOptions> redisOptions,
        MasterDataEvents events)
    {
        _events      = events;
        _materials   = materials;
        _catalog     = catalog;
        _warehouses  = warehouses;
        _audit       = audit;
        _uow         = uow;
        _currentUser = currentUser;
        _clock       = clock;
        _cache       = cache;
        _cacheTtl    = TimeSpan.FromSeconds(Math.Max(10, redisOptions.Value.DefaultTtlSeconds));
    }

    /// <summary>Cột được phép sắp xếp; service whitelist để chặn SQL injection qua ORDER BY.</summary>
    public static IReadOnlyDictionary<string, string> AllowedSortColumns => SortColumns;

    public async Task<PagedResult<MaterialListItemDto>> SearchAsync(
        PagedQuery query,
        int? categoryId,
        int? warehouseId,
        int? supplierId = null,
        bool? allowSizeRounding = null,
        string? materialRoutingType = null,
        string? materialCode = null,
        string? materialName = null,
        bool? onlyValid = null,
        CancellationToken cancellationToken = default)
    {
        var page = await _materials.SearchAsync(
            query, categoryId, warehouseId, supplierId, allowSizeRounding, materialRoutingType,
            materialCode, materialName, onlyValid, cancellationToken);

        return new PagedResult<MaterialListItemDto>(
            page.Items.Select(ToListItem).ToList(),
            page.Page,
            page.PageSize,
            page.TotalCount);
    }

    public Task<MaterialDetailDto> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
        _cache.GetOrCreateAsync(
            CacheKeys.Material(id),
            _cacheTtl,
            async ct =>
            {
                var material = await _materials.GetByIdAsync(id, ct)
                               ?? throw new NotFoundException(AuditEntityTypes.Material, id);

                return ToDetail(material);
            },
            cancellationToken);

    public async Task<MaterialDetailDto> CreateAsync(
        CreateMaterialRequest request,
        CancellationToken cancellationToken = default)
    {
        ValidatePackingRule(request.PackingRequired, request.MasterMaterialSize);
        await EnsureSupplierExistsAsync(request.SupplierId, cancellationToken);
        await EnsureDefaultBinValidAsync(request.DestinationWarehouseId ?? request.DefaultWarehouseId, request.DefaultBinId, cancellationToken);

        var code = request.MaterialCode.Trim().ToUpperInvariant();

        if (await _materials.GetByCodeAsync(code, cancellationToken) is not null)
        {
            throw new BusinessRuleException(
                ErrorCodes.DuplicateCode,
                $"Material code '{code}' already exists.");
        }

        var entity = new Material
        {
            MaterialCode           = code,
            MaterialName           = request.MaterialName.Trim(),
            Description            = request.Description?.Trim(),
            CategoryId             = request.CategoryId,
            UomId                  = request.UomId,
            SupplierId             = request.SupplierId,
            DefaultWarehouseId     = request.DefaultWarehouseId,
            DestinationWarehouseId = request.DestinationWarehouseId,
            DefaultBinId           = request.DefaultBinId,
            ExpiryDate             = request.ExpiryDate,
            MaterialRoutingType    = NormalizeRoutingType(request.MaterialRoutingType),
            BudgetRequired         = request.BudgetRequired,
            PackingRequired        = request.PackingRequired,
            MasterMaterialSize     = request.MasterMaterialSize,
            AllowSizeRounding      = request.AllowSizeRounding,
            FIFORequired           = request.FIFORequired,
            StandardPrice          = request.StandardPrice,
            MinStockLevel          = request.MinStockLevel,
            IsActive               = true,
            CreatedAt              = _clock.UtcNow,
            CreatedBy              = _currentUser.UserId
        };

        var id = await _uow.ExecuteInTransactionAsync(async ct =>
        {
            var newId = await _materials.InsertAsync(entity, ct);

            await _events.ChangedAsync<MaterialChanged>(newId, ct);

            await _audit.LogAsync(
                AuditActions.Create,
                AuditEntityTypes.Material,
                newId,
                newValue: entity,
                description: $"Created material {entity.MaterialCode} - {entity.MaterialName}",
                cancellationToken: ct);

            return newId;
        }, cancellationToken: cancellationToken);

        await _cache.RemoveManyAsync([CacheKeys.Material(id), CacheKeys.Dashboard], cancellationToken);

        return await GetByIdAsync(id, cancellationToken);
    }

    public async Task<MaterialDetailDto> UpdateAsync(
        int id,
        UpdateMaterialRequest request,
        CancellationToken cancellationToken = default)
    {
        ValidatePackingRule(request.PackingRequired, request.MasterMaterialSize);
        await EnsureSupplierExistsAsync(request.SupplierId, cancellationToken);
        await EnsureDefaultBinValidAsync(request.DestinationWarehouseId ?? request.DefaultWarehouseId, request.DefaultBinId, cancellationToken);

        var existing = await _materials.GetByIdAsync(id, cancellationToken)
                       ?? throw new NotFoundException(AuditEntityTypes.Material, id);

        var rowVersion = RowVersionCodec.Decode(request.RowVersion);

        var updated = new Material
        {
            Id                     = id,
            MaterialCode           = existing.MaterialCode, // mã vật tư không đổi sau khi tạo
            MaterialName           = request.MaterialName.Trim(),
            Description            = request.Description?.Trim(),
            CategoryId             = request.CategoryId,
            UomId                  = request.UomId,
            SupplierId             = request.SupplierId,
            DefaultWarehouseId     = request.DefaultWarehouseId,
            DestinationWarehouseId = request.DestinationWarehouseId,
            DefaultBinId           = request.DefaultBinId,
            ExpiryDate             = request.ExpiryDate,
            MaterialRoutingType    = NormalizeRoutingType(request.MaterialRoutingType),
            BudgetRequired         = request.BudgetRequired,
            PackingRequired        = request.PackingRequired,
            MasterMaterialSize     = request.MasterMaterialSize,
            AllowSizeRounding      = request.AllowSizeRounding,
            FIFORequired           = request.FIFORequired,
            StandardPrice          = request.StandardPrice,
            MinStockLevel          = request.MinStockLevel,
            IsActive               = request.IsActive,
            UpdatedAt              = _clock.UtcNow,
            UpdatedBy              = _currentUser.UserId
        };

        await _uow.ExecuteInTransactionAsync(async ct =>
        {
            var affected = await _materials.UpdateAsync(updated, rowVersion, ct);

            if (affected == 0)
            {
                throw new ConflictException(
                    ErrorCodes.ConcurrencyConflict,
                    "This material was updated by another user. Please refresh the data and try again.");
            }

            await _events.ChangedAsync<MaterialChanged>(id, ct);

            await _audit.LogAsync(
                AuditActions.Update,
                AuditEntityTypes.Material,
                id,
                oldValue: existing,
                newValue: updated,
                description: $"Updated material {existing.MaterialCode}",
                cancellationToken: ct);

            return affected;
        }, cancellationToken: cancellationToken);

        await _cache.RemoveManyAsync([CacheKeys.Material(id), CacheKeys.Dashboard], cancellationToken);

        return await GetByIdAsync(id, cancellationToken);
    }

    public async Task SetActiveAsync(int id, bool isActive, CancellationToken cancellationToken = default)
    {
        var existing = await _materials.GetByIdAsync(id, cancellationToken)
                       ?? throw new NotFoundException(AuditEntityTypes.Material, id);

        if (existing.IsActive == isActive)
        {
            return;
        }

        await _uow.ExecuteInTransactionAsync(async ct =>
        {
            var affected = await _materials.SetActiveAsync(
                id, isActive, _currentUser.UserId ?? 0, _clock.UtcNow, ct);

            await _events.ChangedAsync<MaterialChanged>(id, ct);

            await _audit.LogAsync(
                isActive ? AuditActions.Activate : AuditActions.Deactivate,
                AuditEntityTypes.Material,
                id,
                oldValue: new { existing.IsActive },
                newValue: new { IsActive = isActive },
                description: $"{(isActive ? "Activated" : "Deactivated")} material {existing.MaterialCode}",
                cancellationToken: ct);

            return affected;
        }, cancellationToken: cancellationToken);

        await _cache.RemoveManyAsync([CacheKeys.Material(id), CacheKeys.Dashboard], cancellationToken);
    }

    /// <summary>spec 3.2: PackingRequired = true thì kiện phải có kích thước thật.</summary>
    private static void ValidatePackingRule(bool packingRequired, decimal masterSize)
    {
        if (masterSize <= 0)
        {
            throw new BusinessRuleException(
                MasterDataErrors.InvalidPackingSize,
                "MasterMaterialSize must be greater than 0.");
        }

        if (packingRequired && masterSize < 1)
        {
            throw new BusinessRuleException(
                MasterDataErrors.InvalidPackingSize,
                "When packing is required, MasterMaterialSize must be at least 1.");
        }
    }

    private async Task EnsureSupplierExistsAsync(int? supplierId, CancellationToken ct)
    {
        if (!supplierId.HasValue)
        {
            return;
        }

        if (await _catalog.GetSupplierByIdAsync(supplierId.Value, ct) is null)
        {
            throw new BusinessRuleException(
                ErrorCodes.ValidationFailed,
                $"Supplier #{supplierId.Value} was not found.");
        }
    }

    private async Task EnsureDefaultBinValidAsync(int? warehouseId, int? binId, CancellationToken ct)
    {
        if (!binId.HasValue)
        {
            return;
        }

        if (!warehouseId.HasValue)
        {
            throw new BusinessRuleException(
                ErrorCodes.ValidationFailed,
                "Please select a Default Warehouse (or Destination Warehouse) before assigning a Bin/Location.");
        }

        var bins = await _warehouses.GetBinsAsync(warehouseId.Value, ct);
        if (bins.All(b => b.Id != binId.Value))
        {
            throw new BusinessRuleException(
                ErrorCodes.ValidationFailed,
                "The selected Bin/Location does not belong to the chosen default/destination warehouse.");
        }
    }

    private static string NormalizeRoutingType(string? routingType)
    {
        var normalized = string.IsNullOrWhiteSpace(routingType)
            ? MaterialRoutingTypes.Normal
            : routingType.Trim();

        if (!MaterialRoutingTypes.All.Contains(normalized))
        {
            throw new BusinessRuleException(
                ErrorCodes.ValidationFailed,
                $"Invalid MaterialRoutingType '{normalized}'. Allowed values: Normal, Paint, Special.");
        }

        return normalized;
    }

    private static MaterialListItemDto ToListItem(Material m) => new(
        m.Id, m.MaterialCode, m.MaterialName, m.CategoryName, m.UomCode,
        m.SupplierId, m.SupplierCode, m.SupplierName,
        m.DefaultWarehouseCode, m.BudgetRequired, m.PackingRequired,
        m.MasterMaterialSize, m.AllowSizeRounding, m.FIFORequired, m.StandardPrice, m.IsActive,
        m.MaterialRoutingType, m.DefaultWarehouseId, m.DestinationWarehouseId, m.DestinationWarehouseCode,
        m.DefaultBinId, m.DefaultBinCode, m.DefaultBinName, m.ExpiryDate);

    private static MaterialDetailDto ToDetail(Material m) => new(
        m.Id, m.MaterialCode, m.MaterialName, m.Description,
        m.CategoryId, m.CategoryCode, m.CategoryName,
        m.UomId, m.UomCode, m.UomName,
        m.SupplierId, m.SupplierCode, m.SupplierName,
        m.DefaultWarehouseId, m.DefaultWarehouseCode, m.DefaultWarehouseName,
        m.DestinationWarehouseId, m.DestinationWarehouseCode, m.DestinationWarehouseName,
        m.BudgetRequired, m.PackingRequired, m.MasterMaterialSize, m.AllowSizeRounding, m.FIFORequired,
        m.StandardPrice, m.MinStockLevel, m.IsActive,
        m.CreatedAt, m.UpdatedAt, RowVersionCodec.Encode(m.RowVersion),
        m.MaterialRoutingType, m.DefaultBinId, m.DefaultBinCode, m.DefaultBinName, m.ExpiryDate);
}
