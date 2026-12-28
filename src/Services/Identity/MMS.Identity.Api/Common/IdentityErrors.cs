namespace MMS.Identity.Common;

/// <summary>Mã lỗi nghiệp vụ của Identity. Mã chung (NOT_FOUND, FORBIDDEN...) nằm ở ErrorCodes trong BuildingBlocks.</summary>
public static class IdentityErrors
{
    public const string InvalidCredentials  = "INVALID_CREDENTIALS";
    public const string UserInactive        = "USER_INACTIVE";
    public const string RefreshTokenInvalid = "REFRESH_TOKEN_INVALID";
    public const string RefreshTokenExpired = "REFRESH_TOKEN_EXPIRED";
}
