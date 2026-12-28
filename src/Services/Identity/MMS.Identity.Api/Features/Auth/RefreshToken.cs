namespace MMS.Identity.Features.Auth;

/// <summary>
/// Refresh token đã băm (bảng dbo.RefreshTokens).
/// Chỉ lưu SHA-256 của token, không lưu token thô (spec 19.4).
/// </summary>
public sealed class RefreshToken
{
    public long      Id { get; set; }
    public int       UserId { get; set; }
    public string    TokenHash { get; set; } = string.Empty;
    public DateTime  ExpiresAt { get; set; }
    public DateTime  CreatedAt { get; set; }
    public string?   CreatedByIp { get; set; }
    public string?   DeviceId { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string?   RevokedReason { get; set; }
    public string?   ReplacedByTokenHash { get; set; }

    public bool IsActive(DateTime utcNow) => RevokedAt is null && ExpiresAt > utcNow;
}
