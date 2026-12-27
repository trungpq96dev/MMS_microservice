namespace MMS.BuildingBlocks;

/// <summary>
/// Danh sách Access Token (jti) đã bị thu hồi trước hạn (logout / khóa tài khoản).
/// Lưu trong Redis với TTL đúng bằng thời gian sống còn lại của JWT (QĐ-39).
/// </summary>
public interface ITokenBlacklistService
{
    Task RevokeAsync(string jti, TimeSpan remainingTtl, CancellationToken ct = default);

    Task<bool> IsRevokedAsync(string jti, CancellationToken ct = default);
}
