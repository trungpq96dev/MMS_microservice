namespace MMS.Identity.Features.Users;

public interface IUserRepository
{
    Task<User?> GetByUserNameAsync(string userName, CancellationToken cancellationToken = default);

    Task<User?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    Task<PagedResult<User>> SearchAsync(
        PagedQuery query, UserFilter? filter = null, CancellationToken cancellationToken = default);

    Task<int> InsertAsync(User user, CancellationToken cancellationToken = default);

    Task<int> UpdateAsync(User user, byte[] rowVersion, CancellationToken cancellationToken = default);

    Task<int> SetActiveAsync(int id, bool isActive, DateTime whenUtc, int? updatedBy, CancellationToken cancellationToken = default);

    Task<int> ResetPasswordAsync(int id, string passwordHash, bool mustChangePassword, DateTime whenUtc, int? updatedBy, CancellationToken cancellationToken = default);

    Task SetRolesAsync(int userId, IReadOnlyCollection<int> roleIds, DateTime whenUtc, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Role>> ListAllRolesAsync(CancellationToken cancellationToken = default);

    Task<Role?> GetRoleByIdAsync(int id, CancellationToken cancellationToken = default);

    Task<int> UpdateRoleAsync(int id, string name, string? description, bool isActive, CancellationToken cancellationToken = default);

    Task UpdateLastLoginAsync(int userId, DateTime whenUtc, CancellationToken cancellationToken = default);

    /// <summary>Đặt lại mật khẩu cho các tài khoản demo còn placeholder (seed).</summary>
    Task<int> SetPasswordHashAsync(string userName, string passwordHash, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> GetPendingSeedUserNamesAsync(string placeholder, CancellationToken cancellationToken = default);
}
