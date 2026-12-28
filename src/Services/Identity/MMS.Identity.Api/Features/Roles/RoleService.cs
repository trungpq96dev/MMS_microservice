namespace MMS.Identity.Features.Roles;

/// <summary>Vai trò và bộ quyền của từng vai trò.</summary>
public sealed class RoleService(
    IUserRepository users,
    IRbacRepository rbac,
    DynamicPermissionService permissionService,
    IAuditService audit,
    IUnitOfWork uow,
    ICurrentUser currentUser,
    ICacheService cache,
    IdentityEvents events)
{
    private readonly IUserRepository _users = users;
    private readonly IRbacRepository _rbac = rbac;
    private readonly DynamicPermissionService _permissionService = permissionService;
    private readonly IAuditService _audit = audit;
    private readonly IUnitOfWork _uow = uow;
    private readonly ICurrentUser _currentUser = currentUser;
    private readonly ICacheService _cache = cache;
    private readonly IdentityEvents _events = events;

    // ------------------------------------------------------------------ Roles & Permissions

    public Task<IReadOnlyList<PermissionItemDto>> ListPermissionsAsync(CancellationToken cancellationToken = default) =>
        _rbac.ListPermissionsAsync(cancellationToken);

    public async Task<IReadOnlyList<RoleMasterDto>> ListRolesAsync(CancellationToken cancellationToken = default)
    {
        var roles       = await _users.ListAllRolesAsync(cancellationToken);
        var permsByRole = await _rbac.ListAllRolePermissionCodesAsync(cancellationToken);
        return roles.Select(r => ToRoleDto(r, permsByRole)).ToList();
    }

    public async Task<RoleMasterDto> CreateRoleAsync(
        CreateRoleRequest request, CancellationToken cancellationToken = default)
    {
        var code = request.Code.Trim();
        var existingRoles = await _users.ListAllRolesAsync(cancellationToken);
        if (existingRoles.Any(r => string.Equals(r.Code, code, StringComparison.OrdinalIgnoreCase)))
        {
            throw new BusinessRuleException(ErrorCodes.DuplicateCode, $"Role code '{code}' already exists.");
        }

        var name        = request.Name.Trim();
        var description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        var perms       = request.PermissionCodes ?? [];

        var newId = await _uow.ExecuteInTransactionAsync(async ct =>
        {
            var id = await _rbac.InsertRoleAsync(code, name, description, request.IsActive, ct);
            if (perms.Count > 0)
            {
                await _rbac.SetRolePermissionsAsync(id, perms, _currentUser.UserId, ct);
            }

            await _events.RoleChangedAsync(id, ct);

            await _audit.LogAsync(AuditActions.Create, AuditEntityTypes.Role, id,
                newValue: new { Code = code, Name = name, Description = description, request.IsActive, PermissionCount = perms.Count },
                description: $"Created new role {code} ({perms.Count} permissions)",
                cancellationToken: ct);
            return id;
        }, cancellationToken: cancellationToken);

        await _cache.RemoveAsync(CacheKeys.Roles, cancellationToken);
        _permissionService.Invalidate();

        var created     = await _users.GetRoleByIdAsync(newId, cancellationToken)
                          ?? throw new NotFoundException(AuditEntityTypes.Role, newId);
        var permsByRole = await _rbac.ListAllRolePermissionCodesAsync(cancellationToken);
        return ToRoleDto(created, permsByRole);
    }

    public async Task<RoleMasterDto> UpdateRoleAsync(
        int id, UpdateRoleRequest request, CancellationToken cancellationToken = default)
    {
        var existing = await _users.GetRoleByIdAsync(id, cancellationToken)
                       ?? throw new NotFoundException(AuditEntityTypes.Role, id);

        var isAdminRole = string.Equals(existing.Code, RoleCodes.Admin, StringComparison.OrdinalIgnoreCase);
        if (isAdminRole && !request.IsActive)
        {
            throw new BusinessRuleException(ErrorCodes.ValidationFailed,
                "Cannot deactivate the system Admin role.");
        }

        var name        = request.Name.Trim();
        var description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();

        await _uow.ExecuteInTransactionAsync(async ct =>
        {
            var affected = await _users.UpdateRoleAsync(id, name, description, request.IsActive, ct);

            // Admin luôn giữ full quyền trong hệ thống; các vai trò khác cập nhật ma trận quyền động theo yêu cầu.
            if (request.PermissionCodes is not null && !isAdminRole)
            {
                await _rbac.SetRolePermissionsAsync(id, request.PermissionCodes, _currentUser.UserId, ct);
            }

            await _events.RoleChangedAsync(id, ct);

            await _audit.LogAsync(AuditActions.Update, AuditEntityTypes.Role, id,
                oldValue: new { existing.Name, existing.Description, existing.IsActive },
                newValue: new
                {
                    Name = name,
                    Description = description,
                    request.IsActive,
                    PermissionCount = request.PermissionCodes?.Count
                },
                description: $"Updated role {existing.Code}",
                cancellationToken: ct);
            return affected;
        }, cancellationToken: cancellationToken);

        await _cache.RemoveAsync(CacheKeys.Roles, cancellationToken);
        _permissionService.Invalidate();

        var updated     = await _users.GetRoleByIdAsync(id, cancellationToken)
                          ?? throw new NotFoundException(AuditEntityTypes.Role, id);
        var permsByRole = await _rbac.ListAllRolePermissionCodesAsync(cancellationToken);
        return ToRoleDto(updated, permsByRole);
    }

    private static RoleMasterDto ToRoleDto(Role r, IReadOnlyDictionary<int, List<string>> permsByRole)
    {
        var grantedPermissions = permsByRole.TryGetValue(r.Id, out var list)
            ? (IReadOnlyList<string>)list.OrderBy(p => p, StringComparer.Ordinal).ToList()
            : [];

        return new RoleMasterDto(
            r.Id,
            r.Code,
            r.Name,
            r.Description,
            r.IsActive,
            r.CreatedAt,
            r.UserCount,
            grantedPermissions);
    }
}
