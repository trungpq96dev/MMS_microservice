namespace MMS.Identity.Features.Auth;

public interface IRefreshTokenRepository
{
    Task<long> InsertAsync(RefreshToken token, CancellationToken cancellationToken = default);

    Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken cancellationToken = default);

    /// <summary>
    /// Thu hồi một token. Trả số dòng đổi: 0 nghĩa là có người khác vừa thu
    /// hồi nó trước, tức mình thua cuộc đua xoay vòng (C21).
    /// </summary>
    Task<int> RevokeAsync(long id, string reason, string? replacedByTokenHash, DateTime whenUtc, CancellationToken cancellationToken = default);

    Task<int> RevokeAllForUserAsync(int userId, string reason, DateTime whenUtc, CancellationToken cancellationToken = default);
}
