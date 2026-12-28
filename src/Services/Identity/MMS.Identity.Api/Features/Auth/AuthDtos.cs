namespace MMS.Identity.Features.Auth;

/// <summary>Yêu cầu đăng nhập.</summary>
public sealed record LoginRequest(string UserName, string Password);

/// <summary>Yêu cầu làm mới token.</summary>
public sealed record RefreshTokenRequest(string RefreshToken);

/// <summary>Yêu cầu đăng xuất (thu hồi refresh token hiện tại).</summary>
public sealed record LogoutRequest(string? RefreshToken);

/// <summary>Kết quả đăng nhập / làm mới token.</summary>
public sealed record AuthResponse(
    string AccessToken,
    DateTime AccessTokenExpiresAt,
    string RefreshToken,
    DateTime RefreshTokenExpiresAt,
    CurrentUserDto User);

/// <summary>Thông tin người dùng hiện tại, dùng cho GET /api/auth/me.</summary>
public sealed record CurrentUserDto(
    int Id,
    string UserName,
    string FullName,
    string Email,
    int? DepartmentId,
    string? DepartmentName,
    IReadOnlyList<string> Roles,
    bool MustChangePassword,
    string? PhoneNumber = null,
    string? JobTitle = null,
    IReadOnlyList<string>? Permissions = null);
