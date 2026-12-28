using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace MMS.Identity.Features.Auth;

/// <summary>
/// Phát hành access token (JWT HS256) và refresh token (QĐ-08).
/// Refresh token là chuỗi ngẫu nhiên 64 byte; database chỉ lưu SHA-256 của nó,
/// nên lộ database cũng không dùng lại được token.
/// </summary>
public sealed class JwtTokenService : IJwtTokenService
{
    private readonly JwtOptions        _options;
    private readonly JwtKeyProvider    _keyProvider;
    private readonly IDateTimeProvider _clock;

    public JwtTokenService(
        IOptions<JwtOptions> options,
        JwtKeyProvider keyProvider,
        IDateTimeProvider clock)
    {
        _options     = options.Value;
        _keyProvider = keyProvider;
        _clock       = clock;
    }

    public (string Token, DateTime ExpiresAtUtc) CreateAccessToken(User user)
    {
        var now       = _clock.UtcNow;
        var expiresAt = now.AddMinutes(_options.AccessTokenMinutes);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub,   user.Id.ToString()),
            new(JwtRegisteredClaimNames.Jti,   Guid.NewGuid().ToString()),
            new(ClaimTypes.NameIdentifier,     user.Id.ToString()),
            new(ClaimTypes.Name,               user.UserName),
            new(MmsClaimTypes.FullName,        user.FullName),
            new(JwtRegisteredClaimNames.Email, user.Email)
        };

        if (user.DepartmentId.HasValue)
        {
            claims.Add(new Claim(MmsClaimTypes.DepartmentId, user.DepartmentId.Value.ToString()));
        }

        // Role claim: ASP.NET Core dùng để kiểm policy; quyền thật vẫn kiểm ở Backend (spec 2.2).
        claims.AddRange(user.Roles.Select(role => new Claim(ClaimTypes.Role, role)));

        var credentials = new SigningCredentials(_keyProvider.Key, SecurityAlgorithms.RsaSha256);

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer             = _options.Issuer,
            Audience           = _options.Audience,
            Subject            = new ClaimsIdentity(claims),
            NotBefore          = now,
            Expires            = expiresAt,
            IssuedAt           = now,
            SigningCredentials = credentials
        };

        var token = new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }
            .CreateToken(descriptor);

        return (token, expiresAt);
    }

    public (string Token, string TokenHash, DateTime ExpiresAtUtc) CreateRefreshToken()
    {
        var raw   = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(64));
        var hash  = HashRefreshToken(raw);
        var until = _clock.UtcNow.AddDays(_options.RefreshTokenDays);

        return (raw, hash, until);
    }

    public string HashRefreshToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
