using Microsoft.Extensions.Options;

namespace MMS.MasterData.Features.Departments;

public sealed class DepartmentService(
    IDepartmentRepository departments,
    IAuditService audit,
    IUnitOfWork uow,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    ICacheService cache,
    IOptions<RedisOptions> redisOptions,
    MasterDataEvents events,
    IUserReplicaRepository users)
{
    private readonly IDepartmentRepository _departments = departments;
    private readonly IAuditService _audit = audit;
    private readonly IUnitOfWork _uow = uow;
    private readonly ICurrentUser _currentUser = currentUser;
    private readonly IDateTimeProvider _clock = clock;
    private readonly ICacheService _cache = cache;
    private readonly TimeSpan _cacheTtl = TimeSpan.FromSeconds(Math.Max(10, redisOptions.Value.DefaultTtlSeconds));
    private readonly MasterDataEvents _events = events;
    private readonly IUserReplicaRepository _users = users;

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

    /// <summary>Thay cho FK sang Users, giờ nằm ở database của Identity.</summary>
    private async Task EnsureManagerExistsAsync(int? managerUserId, CancellationToken ct)
    {
        if (managerUserId is { } id && !await _users.ExistsAsync(id, ct))
        {
            throw new BusinessRuleException(ErrorCodes.ValidationFailed, $"Manager user #{id} was not found.");
        }
    }

    private static DepartmentDto ToDto(Department d) => new(
        d.Id, d.Code, d.Name, d.ManagerUserId, d.ManagerUserName, d.IsActive,
        RowVersionCodec.Encode(d.RowVersion));

    private static WarehouseDto ToDto(Warehouse w) => new(
        w.Id, w.Code, w.Name, w.WarehouseType, w.Description, w.IsActive,
        RowVersionCodec.Encode(w.RowVersion));
}
