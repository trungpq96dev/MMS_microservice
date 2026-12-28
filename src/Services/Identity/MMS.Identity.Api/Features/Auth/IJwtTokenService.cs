namespace MMS.Identity.Features.Auth;

/// <summary>Sinh access token (JWT) và refresh token (QĐ-08).</summary>
public interface IJwtTokenService
{
    /// <summary>Sinh access token kèm thời điểm hết hạn.</summary>
    (string Token, DateTime ExpiresAtUtc) CreateAccessToken(User user);

    /// <summary>Sinh refresh token thô; chỉ hash của nó được lưu xuống DB.</summary>
    (string Token, string TokenHash, DateTime ExpiresAtUtc) CreateRefreshToken();

    /// <summary>Băm refresh token để tra cứu/so khớp.</summary>
    string HashRefreshToken(string token);
}
