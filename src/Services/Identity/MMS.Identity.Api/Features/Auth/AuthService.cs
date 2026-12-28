using Microsoft.Extensions.Logging;

namespace MMS.Identity.Features.Auth;

/// <summary>
/// Đăng nhập, làm mới và thu hồi token (QĐ-08).
/// Refresh token được xoay vòng mỗi lần dùng; phát hiện dùng lại token đã thu hồi
/// thì thu hồi toàn bộ token của user đó.
/// </summary>
public sealed class AuthService
{
    private readonly IUserRepository          _users;
    private readonly DynamicPermissionService _permissions;
    private readonly IRefreshTokenRepository  _refreshTokens;
    private readonly IPasswordHasher          _passwordHasher;
    private readonly IJwtTokenService         _tokens;
    private readonly ITokenBlacklistService   _blacklist;
    private readonly IAuditService            _audit;
    private readonly IUnitOfWork              _uow;
    private readonly ICurrentUser             _currentUser;
    private readonly IDateTimeProvider        _clock;
    private readonly ILogger<AuthService>     _logger;

    public AuthService(
        IUserRepository users,
        DynamicPermissionService permissions,
        IRefreshTokenRepository refreshTokens,
        IPasswordHasher passwordHasher,
        IJwtTokenService tokens,
        ITokenBlacklistService blacklist,
        IAuditService audit,
        IUnitOfWork uow,
        ICurrentUser currentUser,
        IDateTimeProvider clock,
        ILogger<AuthService> logger)
    {
        _users          = users;
        _permissions    = permissions;
        _refreshTokens  = refreshTokens;
        _passwordHasher = passwordHasher;
        _tokens         = tokens;
        _blacklist      = blacklist;
        _audit          = audit;
        _uow            = uow;
        _currentUser    = currentUser;
        _clock          = clock;
        _logger         = logger;
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        var user = await _users.GetByUserNameAsync(request.UserName, cancellationToken);

        // Cùng một thông báo cho "không có user" và "sai mật khẩu" để không lộ tài khoản nào tồn tại.
        if (user is null || !_passwordHasher.Verify(request.Password, user.PasswordHash))
        {
            await RecordFailedLoginAsync(request.UserName, "Invalid username or password", cancellationToken);
            throw new UnauthorizedException(IdentityErrors.InvalidCredentials, "Invalid username or password.");
        }

        if (!user.IsActive)
        {
            await RecordFailedLoginAsync(request.UserName, "Account is locked", cancellationToken);
            throw new UnauthorizedException(IdentityErrors.UserInactive, "Account has been locked.");
        }

        return await _uow.ExecuteInTransactionAsync(async ct =>
        {
            var response = await IssueTokensAsync(user, ct);

            await _users.UpdateLastLoginAsync(user.Id, _clock.UtcNow, ct);
            await _audit.LogAsAsync(
                user.Id,
                user.UserName,
                AuditActions.Login,
                AuditEntityTypes.User,
                user.Id,
                $"Signed in successfully: {user.UserName}",
                ct);

            return response;
        }, cancellationToken: cancellationToken);
    }

    public async Task<AuthResponse> RefreshAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            throw new UnauthorizedException(IdentityErrors.RefreshTokenInvalid, "Invalid refresh token.");
        }

        var hash     = _tokens.HashRefreshToken(request.RefreshToken);
        var existing = await _refreshTokens.GetByHashAsync(hash, cancellationToken);

        if (existing is null)
        {
            throw new UnauthorizedException(IdentityErrors.RefreshTokenInvalid, "Invalid refresh token.");
        }

        var now = _clock.UtcNow;

        // Token đã thu hồi mà vẫn được dùng lại: coi như bị lộ, thu hồi toàn bộ phiên của user.
        if (existing.RevokedAt is not null)
        {
            _logger.LogWarning(
                "Revoked refresh token reuse detected for user {UserId}; revoking all sessions.",
                existing.UserId);

            await _uow.ExecuteInTransactionAsync(async ct =>
                await _refreshTokens.RevokeAllForUserAsync(
                    existing.UserId, "Reuse of revoked token detected", now, ct),
                cancellationToken: cancellationToken);

            throw new UnauthorizedException(IdentityErrors.RefreshTokenInvalid, "Invalid refresh token.");
        }

        if (existing.ExpiresAt <= now)
        {
            throw new UnauthorizedException(IdentityErrors.RefreshTokenExpired, "Session has expired.");
        }

        var user = await _users.GetByIdAsync(existing.UserId, cancellationToken)
                   ?? throw new UnauthorizedException(IdentityErrors.RefreshTokenInvalid, "Invalid refresh token.");

        if (!user.IsActive)
        {
            throw new UnauthorizedException(IdentityErrors.UserInactive, "Account has been locked.");
        }

        return await _uow.ExecuteInTransactionAsync(async ct =>
        {
            var response = await IssueTokensAsync(user, ct);
            var newHash  = _tokens.HashRefreshToken(response.RefreshToken);

            // Thu hồi token cũ TRƯỚC khi coi cặp mới là hợp lệ. UPDATE có điều
            // kiện RevokedAt IS NULL nên chỉ một giao dịch đổi được dòng; 0
            // dòng nghĩa là tab khác vừa xoay vòng trước. Không kiểm số dòng
            // thì cả hai cùng nhận token mới, chuỗi xoay vòng tách làm đôi, và
            // phát hiện "dùng lại token đã thu hồi" sau đó đá văng cả hai.
            var revoked = await _refreshTokens.RevokeAsync(existing.Id, "Rotated", newHash, now, ct);

            if (revoked == 0)
            {
                throw new UnauthorizedException(
                    IdentityErrors.RefreshTokenInvalid, "Invalid refresh token.");
            }

            await _audit.LogAsAsync(
                user.Id,
                user.UserName,
                AuditActions.TokenRefresh,
                AuditEntityTypes.User,
                user.Id,
                $"Token refreshed: {user.UserName}",
                ct);

            return response;
        }, cancellationToken: cancellationToken);
    }

    public async Task LogoutAsync(LogoutRequest request, CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId;

        await _uow.ExecuteInTransactionAsync(async ct =>
        {
            if (!string.IsNullOrWhiteSpace(request.RefreshToken))
            {
                var hash     = _tokens.HashRefreshToken(request.RefreshToken);
                var existing = await _refreshTokens.GetByHashAsync(hash, ct);

                // Chỉ cho thu hồi token của chính mình.
                if (existing is not null && existing.RevokedAt is null && existing.UserId == userId)
                {
                    await _refreshTokens.RevokeAsync(existing.Id, "Logout", null, _clock.UtcNow, ct);
                }
            }

            await _audit.LogAsync(
                AuditActions.Logout,
                AuditEntityTypes.User,
                userId,
                description: $"Signed out: {_currentUser.UserName}",
                cancellationToken: ct);

            return 0;
        }, cancellationToken: cancellationToken);

        // Thu hồi tức thì Access Token hiện tại qua Redis/Blacklist (QĐ-39):
        // không phải đợi hết 60 phút TTL mới hết hiệu lực.
        if (!string.IsNullOrWhiteSpace(_currentUser.TokenId))
        {
            var remaining = (_currentUser.TokenExpiresAtUtc ?? _clock.UtcNow.AddHours(1)) - _clock.UtcNow;
            if (remaining > TimeSpan.Zero)
            {
                await _blacklist.RevokeAsync(_currentUser.TokenId, remaining, cancellationToken);
            }
        }
    }

    public async Task<CurrentUserDto> GetCurrentUserAsync(CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId
                     ?? throw new UnauthorizedException(ErrorCodes.Unauthorized, "Not authenticated.");

        var user = await _users.GetByIdAsync(userId, cancellationToken)
                   ?? throw new NotFoundException(AuditEntityTypes.User, userId);

        var perms = await _permissions.GetEffectivePermissionsAsync(user.Roles, cancellationToken);
        return ToDto(user, perms);
    }

    private async Task<AuthResponse> IssueTokensAsync(User user, CancellationToken cancellationToken)
    {
        var (accessToken, accessExpires)                = _tokens.CreateAccessToken(user);
        var (refreshToken, refreshHash, refreshExpires) = _tokens.CreateRefreshToken();

        await _refreshTokens.InsertAsync(new RefreshToken
        {
            UserId      = user.Id,
            TokenHash   = refreshHash,
            ExpiresAt   = refreshExpires,
            CreatedAt   = _clock.UtcNow,
            CreatedByIp = _currentUser.IpAddress,
            DeviceId    = _currentUser.DeviceId
        }, cancellationToken);

        var perms = await _permissions.GetEffectivePermissionsAsync(user.Roles, cancellationToken);
        return new AuthResponse(accessToken, accessExpires, refreshToken, refreshExpires, ToDto(user, perms));
    }

    private async Task RecordFailedLoginAsync(string userName, string reason, CancellationToken cancellationToken)
    {
        // Ghi trong transaction riêng và commit, vì ngay sau đó sẽ ném lỗi.
        await _uow.ExecuteInTransactionAsync(async ct =>
        {
            await _audit.LogAnonymousAsync(
                AuditActions.LoginFailed,
                AuditEntityTypes.User,
                userName,
                reason,
                ct);
            return 0;
        }, cancellationToken: cancellationToken);
    }

    private static CurrentUserDto ToDto(User user, IReadOnlyList<string> permissions) => new(
        user.Id,
        user.UserName,
        user.FullName,
        user.Email,
        user.DepartmentId,
        user.DepartmentName,
        user.Roles,
        user.MustChangePassword,
        user.PhoneNumber,
        user.JobTitle,
        permissions);
}
