namespace MMS.MasterData.Features.ShortageReasons;

public sealed class ShortageReasonService(
    IShortageReasonRepository catalog,
    IAuditService audit,
    IUnitOfWork uow,
    ICacheService cache,
    MasterDataEvents events)
{
    private readonly IShortageReasonRepository _catalog = catalog;
    private readonly IAuditService _audit = audit;
    private readonly IUnitOfWork _uow = uow;
    private readonly ICacheService _cache = cache;
    private readonly MasterDataEvents _events = events;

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

    private static ShortageReasonDto ToShortageReasonDto(ShortageReason r) => new(
        r.Id, r.Code, r.NameEn, r.NameVi, r.Scope, r.SortOrder, r.IsActive, r.CreatedAt);
}
