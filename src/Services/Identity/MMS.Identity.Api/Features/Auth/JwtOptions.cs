namespace MMS.Identity.Features.Auth;

/// <summary>Phần phát hành token; chỉ Identity có khóa riêng.</summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "MMS.Identity";
    public string Audience { get; set; } = "MMS.Client";
    public int AccessTokenMinutes { get; set; } = 60;
    public int RefreshTokenDays { get; set; } = 7;

    /// <summary>Khóa RSA dạng PEM, đặt bằng MMS_Jwt__PrivateKeyPem.</summary>
    public string? PrivateKeyPem { get; set; }

    /// <summary>Hoặc đường dẫn tới file PEM (Docker secret).</summary>
    public string? PrivateKeyPath { get; set; }
}
