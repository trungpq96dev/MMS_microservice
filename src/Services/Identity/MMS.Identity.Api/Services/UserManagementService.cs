namespace MMS.Identity;

/// <summary>Quản trị Master User và Master Role (chỉ Admin, spec 2.2, 3.3).</summary>
public sealed class UserManagementService
{
    private readonly IUserRepository         _users;
    private readonly IRbacRepository         _rbac;
    private readonly DynamicPermissionService _permissionService;
    private readonly IDepartmentReplicaRepository   _departments;
    private readonly IRefreshTokenRepository _refreshTokens;
    private readonly IPasswordHasher         _passwordHasher;
    private readonly IAuditService           _audit;
    private readonly IUnitOfWork             _uow;
    private readonly ICurrentUser            _currentUser;
    private readonly IDateTimeProvider       _clock;
    private readonly ICacheService           _cache;
    private readonly IdentityEvents          _events;

    public UserManagementService(
        IUserRepository users,
        IRbacRepository rbac,
        DynamicPermissionService permissionService,
        IDepartmentReplicaRepository departments,
        IRefreshTokenRepository refreshTokens,
        IPasswordHasher passwordHasher,
        IAuditService audit,
        IUnitOfWork uow,
        ICurrentUser currentUser,
        IDateTimeProvider clock,
        ICacheService cache,
        IdentityEvents events)
    {
        _users             = users;
        _rbac              = rbac;
        _permissionService = permissionService;
        _departments       = departments;
        _refreshTokens     = refreshTokens;
        _passwordHasher    = passwordHasher;
        _audit             = audit;
        _uow               = uow;
        _currentUser       = currentUser;
        _clock             = clock;
        _cache             = cache;
        _events            = events;
    }

    // ------------------------------------------------------------------ Users

    public async Task<PagedResult<UserAdminDto>> SearchUsersAsync(
        PagedQuery query, UserFilter? filter = null, CancellationToken cancellationToken = default)
    {
        var page = await _users.SearchAsync(query, filter, cancellationToken);
        return new PagedResult<UserAdminDto>(
            page.Items.Select(ToDto).ToList(), page.Page, page.PageSize, page.TotalCount);
    }

    public async Task<UserAdminDto> GetUserAsync(int id, CancellationToken cancellationToken = default)
    {
        var user = await _users.GetByIdAsync(id, cancellationToken)
                   ?? throw new NotFoundException(AuditEntityTypes.User, id);
        return ToDto(user);
    }

    public async Task<UserAdminDto> CreateUserAsync(
        CreateUserRequest request, CancellationToken cancellationToken = default)
    {
        var userName = request.UserName.Trim().ToLowerInvariant();
        if (await _users.GetByUserNameAsync(userName, cancellationToken) is not null)
        {
            throw new BusinessRuleException(ErrorCodes.DuplicateCode, $"Username '{userName}' already exists.");
        }

        if (request.DepartmentId.HasValue)
        {
            _ = await _departments.GetByIdAsync(request.DepartmentId.Value, cancellationToken)
                ?? throw new NotFoundException(AuditEntityTypes.Department, request.DepartmentId.Value);
        }

        var allRoles     = await _users.ListAllRolesAsync(cancellationToken);
        var validRoleIds = ValidateRolesAgainstList(request.RoleIds, allRoles);

        EnsureMayTouchAdmin(new User(), validRoleIds, allRoles);

        var now    = _clock.UtcNow;
        var entity = new User
        {
            UserName           = userName,
            PasswordHash       = _passwordHasher.Hash(request.Password),
            FullName           = request.FullName.Trim(),
            Email              = request.Email.Trim(),
            DepartmentId       = request.DepartmentId,
            PhoneNumber        = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim(),
            JobTitle           = string.IsNullOrWhiteSpace(request.JobTitle) ? null : request.JobTitle.Trim(),
            IsActive           = true,
            MustChangePassword = request.MustChangePassword,
            CreatedAt          = now,
            CreatedBy          = _currentUser.UserId
        };

        var id = await _uow.ExecuteInTransactionAsync(async ct =>
        {
            var newId = await _users.InsertAsync(entity, ct);
            await _users.SetRolesAsync(newId, validRoleIds, now, ct);
            await _events.UserChangedAsync(newId, ct);

            await _audit.LogAsync(AuditActions.Create, AuditEntityTypes.User, newId,
                newValue: new
                {
                    entity.UserName,
                    entity.FullName,
                    entity.Email,
                    entity.DepartmentId,
                    entity.PhoneNumber,
                    RoleIds = validRoleIds
                },
                description: $"Created user account {entity.UserName}",
                cancellationToken: ct);
            return newId;
        }, cancellationToken: cancellationToken);

        return await GetUserAsync(id, cancellationToken);
    }

    public async Task<UserAdminDto> UpdateUserAsync(
        int id, UpdateUserRequest request, CancellationToken cancellationToken = default)
    {
        var existing = await _users.GetByIdAsync(id, cancellationToken)
                       ?? throw new NotFoundException(AuditEntityTypes.User, id);

        if (request.DepartmentId.HasValue)
        {
            _ = await _departments.GetByIdAsync(request.DepartmentId.Value, cancellationToken)
                ?? throw new NotFoundException(AuditEntityTypes.Department, request.DepartmentId.Value);
        }

        var allRoles     = await _users.ListAllRolesAsync(cancellationToken);
        var validRoleIds = ValidateRolesAgainstList(request.RoleIds, allRoles);

        EnsureMayTouchAdmin(existing, validRoleIds, allRoles);

        // Chống tự khóa chính mình: Admin không thể tự vô hiệu hóa hoặc tự tước quyền Admin.
        if (_currentUser.UserId == id)
        {
            if (!request.IsActive)
            {
                throw new BusinessRuleException(ErrorCodes.ValidationFailed,
                    "You cannot deactivate your own currently signed-in account.");
            }

            var adminRole = allRoles.FirstOrDefault(r =>
                string.Equals(r.Code, RoleCodes.Admin, StringComparison.OrdinalIgnoreCase));
            if (adminRole is not null && !validRoleIds.Contains(adminRole.Id))
            {
                throw new BusinessRuleException(ErrorCodes.ValidationFailed,
                    "You cannot remove the Admin role from your own account.");
            }
        }

        var rowVersion = RowVersionCodec.Decode(request.RowVersion);
        var now        = _clock.UtcNow;

        var updated = new User
        {
            Id                 = id,
            UserName           = existing.UserName,
            FullName           = request.FullName.Trim(),
            Email              = request.Email.Trim(),
            DepartmentId       = request.DepartmentId,
            PhoneNumber        = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim(),
            JobTitle           = string.IsNullOrWhiteSpace(request.JobTitle) ? null : request.JobTitle.Trim(),
            IsActive           = request.IsActive,
            MustChangePassword = request.MustChangePassword,
            UpdatedAt          = now,
            UpdatedBy          = _currentUser.UserId
        };

        await _uow.ExecuteInTransactionAsync(async ct =>
        {
            var affected = await _users.UpdateAsync(updated, rowVersion, ct);
            if (affected == 0)
            {
                throw new ConflictException(ErrorCodes.ConcurrencyConflict,
                    "This account was updated by another user. Please refresh the data and try again.");
            }

            await _users.SetRolesAsync(id, validRoleIds, now, ct);
            await _events.UserChangedAsync(id, ct);

            if (!request.IsActive && existing.IsActive)
            {
                await _refreshTokens.RevokeAllForUserAsync(id, "UserDeactivated", now, ct);
            }

            await _audit.LogAsync(AuditActions.Update, AuditEntityTypes.User, id,
                oldValue: new
                {
                    existing.FullName,
                    existing.Email,
                    existing.DepartmentId,
                    existing.PhoneNumber,
                    existing.IsActive,
                    existing.Roles
                },
                newValue: new
                {
                    updated.FullName,
                    updated.Email,
                    updated.DepartmentId,
                    updated.PhoneNumber,
                    updated.IsActive,
                    RoleIds = validRoleIds
                },
                description: $"Updated user account {existing.UserName}",
                cancellationToken: ct);
            return affected;
        }, cancellationToken: cancellationToken);

        return await GetUserAsync(id, cancellationToken);
    }

    public async Task SetUserActiveAsync(int id, bool isActive, CancellationToken cancellationToken = default)
    {
        var existing = await _users.GetByIdAsync(id, cancellationToken)
                       ?? throw new NotFoundException(AuditEntityTypes.User, id);

        EnsureMayTouchAdmin(existing);

        if (!isActive && _currentUser.UserId == id)
        {
            throw new BusinessRuleException(ErrorCodes.ValidationFailed,
                "You cannot deactivate your own currently signed-in account.");
        }

        if (existing.IsActive == isActive)
        {
            return;
        }

        var now = _clock.UtcNow;

        await _uow.ExecuteInTransactionAsync(async ct =>
        {
            var affected = await _users.SetActiveAsync(id, isActive, now, _currentUser.UserId, ct);
            if (affected > 0)
            {
                await _events.UserChangedAsync(id, ct);

                if (!isActive)
                {
                    await _refreshTokens.RevokeAllForUserAsync(id, "UserDeactivated", now, ct);
                }

                await _audit.LogAsync(
                    isActive ? AuditActions.Activate : AuditActions.Deactivate,
                    AuditEntityTypes.User,
                    id,
                    description: isActive
                        ? $"Activated user account {existing.UserName}"
                        : $"Deactivated user account {existing.UserName}",
                    cancellationToken: ct);
            }
            return affected;
        }, cancellationToken: cancellationToken);
    }

    public async Task ResetPasswordAsync(
        int id, ResetUserPasswordRequest request, CancellationToken cancellationToken = default)
    {
        var existing = await _users.GetByIdAsync(id, cancellationToken)
                       ?? throw new NotFoundException(AuditEntityTypes.User, id);

        EnsureMayTouchAdmin(existing);

        var now  = _clock.UtcNow;
        var hash = _passwordHasher.Hash(request.NewPassword);

        await _uow.ExecuteInTransactionAsync(async ct =>
        {
            await _users.ResetPasswordAsync(id, hash, request.MustChangePassword, now, _currentUser.UserId, ct);
            await _refreshTokens.RevokeAllForUserAsync(id, "PasswordResetByAdmin", now, ct);

            await _audit.LogAsync(AuditActions.Update, AuditEntityTypes.User, id,
                description: $"Admin reset password for user {existing.UserName}",
                cancellationToken: ct);
            return 1;
        }, cancellationToken: cancellationToken);
    }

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

    // ---------------------------------------------------------------- Helpers

    /// <summary>
    /// Chỉ Admin mới động được vào tài khoản Admin và mới gán được role Admin.
    ///
    /// Thiếu chốt này thì một role quản trị hẹp — chỉ có <c>Users.Update</c> —
    /// vẫn đặt lại được mật khẩu của Admin, hoặc tự nâng chính mình lên Admin.
    /// Leo thang quyền bằng đúng những quyền đã được cấp hợp lệ, nên không có
    /// dòng log nào trông bất thường (C16).
    /// </summary>
    private void EnsureMayTouchAdmin(User target, IReadOnlyCollection<int>? newRoleIds = null,
        IReadOnlyList<Role>? allRoles = null)
    {
        if (_currentUser.IsInRole(RoleCodes.Admin))
        {
            return;
        }

        if (target.Roles.Any(r => string.Equals(r, RoleCodes.Admin, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ForbiddenException(
                "Only an Admin can modify an account that holds the Admin role.");
        }

        if (newRoleIds is null || allRoles is null)
        {
            return;
        }

        var adminRole = allRoles.FirstOrDefault(r =>
            string.Equals(r.Code, RoleCodes.Admin, StringComparison.OrdinalIgnoreCase));

        if (adminRole is not null && newRoleIds.Contains(adminRole.Id))
        {
            throw new ForbiddenException("Only an Admin can grant the Admin role.");
        }
    }

    private async Task<List<int>> ValidateRolesAsync(IReadOnlyList<int> roleIds, CancellationToken ct)
    {
        var allRoles = await _users.ListAllRolesAsync(ct);
        return ValidateRolesAgainstList(roleIds, allRoles);
    }

    private static List<int> ValidateRolesAgainstList(IReadOnlyList<int> roleIds, IReadOnlyList<Role> allRoles)
    {
        var distinct = roleIds.Distinct().ToList();
        if (distinct.Count == 0)
        {
            throw new BusinessRuleException(ErrorCodes.ValidationFailed,
                "User must be assigned at least one role.");
        }

        var activeIds = allRoles.Where(r => r.IsActive).Select(r => r.Id).ToHashSet();
        var invalid   = distinct.Where(id => !activeIds.Contains(id)).ToList();
        if (invalid.Count > 0)
        {
            throw new BusinessRuleException(ErrorCodes.ValidationFailed,
                "One or more selected roles do not exist or are inactive.");
        }

        return distinct;
    }

    private static UserAdminDto ToDto(User u) => new(
        u.Id,
        u.UserName,
        u.FullName,
        u.Email,
        u.DepartmentId,
        u.DepartmentName,
        u.PhoneNumber,
        u.IsActive,
        u.MustChangePassword,
        u.LastLoginAt,
        u.CreatedAt,
        u.Roles,
        RowVersionCodec.Encode(u.RowVersion),
        u.JobTitle);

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
