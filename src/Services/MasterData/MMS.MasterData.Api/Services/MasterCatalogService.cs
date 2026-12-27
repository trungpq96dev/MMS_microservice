namespace MMS.MasterData;

/// <summary>Quản trị các danh mục Master Data: Nhà cung cấp, Nhóm vật tư, Đơn vị tính.</summary>
public sealed class MasterCatalogService
{
    private readonly IMasterCatalogRepository _catalog;
    private readonly IAuditService            _audit;
    private readonly IUnitOfWork              _uow;
    private readonly ICurrentUser             _currentUser;
    private readonly IDateTimeProvider        _clock;
    private readonly ICacheService            _cache;
    private readonly MasterDataEvents         _events;

    public MasterCatalogService(
        IMasterCatalogRepository catalog,
        IAuditService audit,
        IUnitOfWork uow,
        ICurrentUser currentUser,
        IDateTimeProvider clock,
        ICacheService cache,
        MasterDataEvents events)
    {
        _events      = events;
        _catalog     = catalog;
        _audit       = audit;
        _uow         = uow;
        _currentUser = currentUser;
        _clock       = clock;
        _cache       = cache;
    }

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

    // -------------------------------------------------------- ShortageReasons

    /// <summary>Toàn bộ lý do (kể cả đã ngừng dùng) cho màn Master.</summary>
    public async Task<IReadOnlyList<ShortageReasonDto>> ListShortageReasonsAsync(
        CancellationToken cancellationToken = default)
    {
        var items = await _catalog.ListAllShortageReasonsAsync(cancellationToken);
        return items.Select(ToShortageReasonDto).ToList();
    }

    /// <summary>
    /// Danh sách đổ vào combobox Reason trên tablet: chỉ lý do đang bật và đúng
    /// phạm vi (Scope = Picking/Receiving, cộng thêm các lý do dùng chung Both).
    /// </summary>
    public async Task<IReadOnlyList<ShortageReasonDto>> ListActiveShortageReasonsAsync(
        string? scope, CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(scope) && !ShortageReasonScopes.IsValid(scope))
        {
            throw new BusinessRuleException(
                ErrorCodes.ValidationFailed,
                $"Scope '{scope}' is not valid. Use Picking, Receiving, or Both.");
        }

        var items = await _catalog.ListActiveShortageReasonsAsync(scope, cancellationToken);
        return items.Select(ToShortageReasonDto).ToList();
    }

    public async Task<ShortageReasonDto> CreateShortageReasonAsync(
        CreateShortageReasonRequest request, CancellationToken cancellationToken = default)
    {
        var nameEn = request.NameEn.Trim();
        var nameVi = request.NameVi.Trim();
        var scope  = request.Scope.Trim();

        if (!ShortageReasonScopes.IsValid(scope))
        {
            throw new BusinessRuleException(
                ErrorCodes.ValidationFailed,
                $"Scope '{scope}' is not valid. Use Picking, Receiving, or Both.");
        }

        // Trùng tên trong cùng phạm vi là lỗi nghiệp vụ: combobox sẽ có 2 dòng
        // giống hệt nhau, thủ kho không biết chọn cái nào.
        var existing = await _catalog.ListAllShortageReasonsAsync(cancellationToken);
        if (existing.Any(r => r.Scope == scope
                              && string.Equals(r.NameEn, nameEn, StringComparison.OrdinalIgnoreCase)))
        {
            throw new BusinessRuleException(
                ErrorCodes.DuplicateCode,
                $"Shortage reason '{nameEn}' already exists for scope {scope}.");
        }

        var entity = new ShortageReason
        {
            Code      = await _catalog.NextShortageReasonCodeAsync(cancellationToken),
            NameEn    = nameEn,
            NameVi    = nameVi,
            Scope     = scope,
            SortOrder = request.SortOrder ?? NextSortOrder(existing),
            IsActive  = true
        };

        var id = await _uow.ExecuteInTransactionAsync(async ct =>
        {
            var newId = await _catalog.InsertShortageReasonAsync(entity, ct);
            await _events.ChangedAsync<ShortageReasonChanged>(newId, ct);

            await _audit.LogAsync(AuditActions.Create, AuditEntityTypes.ShortageReason, newId,
                newValue: entity, description: $"Created shortage reason {entity.Code}", cancellationToken: ct);
            return newId;
        }, cancellationToken: cancellationToken);

        await _cache.RemoveAsync(CacheKeys.ShortageReasons, cancellationToken);
        var created = await _catalog.GetShortageReasonByIdAsync(id, cancellationToken)
                      ?? throw new NotFoundException(AuditEntityTypes.ShortageReason, id);
        return ToShortageReasonDto(created);
    }

    public async Task<ShortageReasonDto> UpdateShortageReasonAsync(
        int id, UpdateShortageReasonRequest request, CancellationToken cancellationToken = default)
    {
        var existing = await _catalog.GetShortageReasonByIdAsync(id, cancellationToken)
                       ?? throw new NotFoundException(AuditEntityTypes.ShortageReason, id);

        var nameEn = request.NameEn.Trim();
        var nameVi = request.NameVi.Trim();
        var scope  = request.Scope.Trim();

        if (!ShortageReasonScopes.IsValid(scope))
        {
            throw new BusinessRuleException(
                ErrorCodes.ValidationFailed,
                $"Scope '{scope}' is not valid. Use Picking, Receiving, or Both.");
        }

        await _uow.ExecuteInTransactionAsync(async ct =>
        {
            var affected = await _catalog.UpdateShortageReasonAsync(
                id, nameEn, nameVi, scope, request.SortOrder, request.IsActive, ct);
            await _events.ChangedAsync<ShortageReasonChanged>(id, ct);

            await _audit.LogAsync(AuditActions.Update, AuditEntityTypes.ShortageReason, id,
                oldValue: new { existing.NameEn, existing.NameVi, existing.Scope, existing.SortOrder, existing.IsActive },
                newValue: new { NameEn = nameEn, NameVi = nameVi, Scope = scope, request.SortOrder, request.IsActive },
                description: $"Updated shortage reason {existing.Code}", cancellationToken: ct);
            return affected;
        }, cancellationToken: cancellationToken);

        await _cache.RemoveAsync(CacheKeys.ShortageReasons, cancellationToken);
        var updated = await _catalog.GetShortageReasonByIdAsync(id, cancellationToken)
                      ?? throw new NotFoundException(AuditEntityTypes.ShortageReason, id);
        return ToShortageReasonDto(updated);
    }

    private static int NextSortOrder(IReadOnlyList<ShortageReason> existing) =>
        existing.Count == 0 ? 10 : existing.Max(r => r.SortOrder) + 10;

    // --------------------------------------------------------------- Helpers

    private static string? TrimOrNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static SupplierDto ToSupplierDto(Supplier s) => new(
        s.Id, s.Code, s.Name, s.ContactName, s.Email, s.Phone, s.Address,
        s.IsActive, s.CreatedAt, RowVersionCodec.Encode(s.RowVersion));

    private static MaterialCategoryDto ToCategoryDto(MaterialCategory c) => new(
        c.Id, c.Code, c.Name, c.IsActive, c.CreatedAt, c.MaterialCount);

    private static UnitOfMeasureDto ToUnitDto(UnitOfMeasure u) => new(
        u.Id, u.Code, u.Name, u.DecimalPlaces, u.IsActive, u.MaterialCount);

    private static ShortageReasonDto ToShortageReasonDto(ShortageReason r) => new(
        r.Id, r.Code, r.NameEn, r.NameVi, r.Scope, r.SortOrder, r.IsActive, r.CreatedAt);
}
