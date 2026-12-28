namespace MMS.Identity.Features.Auth;

public sealed class RefreshTokenRepository : IRefreshTokenRepository
{
    private readonly IUnitOfWork _uow;

    public RefreshTokenRepository(IUnitOfWork uow) => _uow = uow;

    public Task<long> InsertAsync(RefreshToken token, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<long>(
            "dbo.usp_RefreshTokens_Insert",
            new
            {
                token.UserId,
                token.TokenHash,
                token.ExpiresAt,
                token.CreatedAt,
                token.CreatedByIp,
                token.DeviceId
            },
            cancellationToken);

    public Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken cancellationToken = default) =>
        _uow.QueryFirstOrDefaultSpAsync<RefreshToken>(
            "dbo.usp_RefreshTokens_GetByHash",
            new { TokenHash = tokenHash },
            cancellationToken);

    public Task<int> RevokeAsync(
        long id, string reason, string? replacedByTokenHash, DateTime whenUtc,
        CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_RefreshTokens_Revoke",
            new
            {
                Id                  = id,
                Reason              = reason,
                ReplacedByTokenHash = replacedByTokenHash,
                WhenUtc             = whenUtc
            },
            cancellationToken);

    public Task<int> RevokeAllForUserAsync(
        int userId, string reason, DateTime whenUtc, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_RefreshTokens_RevokeAllForUser",
            new { UserId = userId, Reason = reason, WhenUtc = whenUtc },
            cancellationToken);
}
