using System.Data;
using Dapper;

namespace MMS.Identity.Features.Users;

public sealed class UserRepository : IUserRepository
{
    private readonly IUnitOfWork _uow;

    public UserRepository(IUnitOfWork uow) => _uow = uow;

    public Task<User?> GetByUserNameAsync(string userName, CancellationToken cancellationToken = default) =>
        LoadSingleAsync("dbo.usp_Users_GetByUserName", new { UserName = userName }, cancellationToken);

    public Task<User?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
        LoadSingleAsync("dbo.usp_Users_GetById", new { Id = id }, cancellationToken);

    public async Task<PagedResult<User>> SearchAsync(
        PagedQuery query, UserFilter? filter = null, CancellationToken cancellationToken = default)
    {
        var parameters = new
        {
            UserName   = filter?.UserName,
            FullName   = filter?.FullName,
            Contact    = filter?.Contact,
            Department = filter?.Department,
            JobTitle   = filter?.JobTitle,
            IsActive = query.IsActive,
            SortBy   = query.SortBy,
            SortDesc = query.SortDescending,
            Offset   = query.Offset,
            PageSize = query.PageSize
        };

        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_Users_Search", parameters, cancellationToken);

        var total    = await grid.ReadSingleAsync<int>();
        var items    = (await grid.ReadAsync<User>()).ToList();
        var roleRows = await grid.ReadAsync<UserRoleRow>();

        var rolesByUser = new Dictionary<int, List<string>>();
        foreach (var row in roleRows)
        {
            if (!rolesByUser.TryGetValue(row.UserId, out var list))
            {
                list = [];
                rolesByUser[row.UserId] = list;
            }
            list.Add(row.Code);
        }

        foreach (var user in items)
        {
            user.Roles = rolesByUser.TryGetValue(user.Id, out var codes) ? codes : [];
        }

        return new PagedResult<User>(items, query.Page, query.PageSize, total);
    }

    public Task<int> InsertAsync(User user, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Users_Insert",
            new
            {
                user.UserName,
                user.PasswordHash,
                user.FullName,
                user.Email,
                user.DepartmentId,
                user.PhoneNumber,
                user.JobTitle,
                user.IsActive,
                user.MustChangePassword,
                user.CreatedAt,
                user.CreatedBy
            },
            cancellationToken);

    public Task<int> UpdateAsync(User user, byte[] rowVersion, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Users_Update",
            new
            {
                user.Id,
                user.FullName,
                user.Email,
                user.DepartmentId,
                user.PhoneNumber,
                user.JobTitle,
                user.IsActive,
                user.MustChangePassword,
                user.UpdatedAt,
                user.UpdatedBy,
                RowVersion = rowVersion
            },
            cancellationToken);

    public Task<int> SetActiveAsync(
        int id, bool isActive, DateTime whenUtc, int? updatedBy, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Users_SetActive",
            new { Id = id, IsActive = isActive, UpdatedAt = whenUtc, UpdatedBy = updatedBy },
            cancellationToken);

    public Task<int> ResetPasswordAsync(
        int id, string passwordHash, bool mustChangePassword, DateTime whenUtc, int? updatedBy,
        CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Users_ResetPassword",
            new
            {
                Id                 = id,
                PasswordHash       = passwordHash,
                MustChangePassword = mustChangePassword,
                UpdatedAt          = whenUtc,
                UpdatedBy          = updatedBy
            },
            cancellationToken);

    public Task SetRolesAsync(
        int userId, IReadOnlyCollection<int> roleIds, DateTime whenUtc, CancellationToken cancellationToken = default)
    {
        var table = new DataTable();
        table.Columns.Add("Id", typeof(int));
        foreach (var roleId in roleIds.Distinct())
        {
            table.Rows.Add(roleId);
        }

        return _uow.ExecuteSpAsync(
            "dbo.usp_Users_SetRoles",
            new
            {
                UserId    = userId,
                RoleIds   = table.AsTableValuedParameter("dbo.IntIdList"),
                CreatedAt = whenUtc
            },
            cancellationToken);
    }

    public async Task<IReadOnlyList<Role>> ListAllRolesAsync(CancellationToken cancellationToken = default) =>
        (await _uow.QuerySpAsync<Role>("dbo.usp_Roles_ListAll", cancellationToken: cancellationToken)).ToList();

    public Task<Role?> GetRoleByIdAsync(int id, CancellationToken cancellationToken = default) =>
        _uow.QueryFirstOrDefaultSpAsync<Role>("dbo.usp_Roles_GetById", new { Id = id }, cancellationToken);

    public Task<int> UpdateRoleAsync(
        int id, string name, string? description, bool isActive, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Roles_Update",
            new { Id = id, Name = name, Description = description, IsActive = isActive },
            cancellationToken);

    public Task UpdateLastLoginAsync(int userId, DateTime whenUtc, CancellationToken cancellationToken = default) =>
        _uow.ExecuteSpAsync(
            "dbo.usp_Users_UpdateLastLogin",
            new { UserId = userId, WhenUtc = whenUtc },
            cancellationToken);

    public Task<int> SetPasswordHashAsync(string userName, string passwordHash, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Users_SetPasswordHash",
            new { UserName = userName, PasswordHash = passwordHash },
            cancellationToken);

    public async Task<IReadOnlyList<string>> GetPendingSeedUserNamesAsync(
        string placeholder, CancellationToken cancellationToken = default)
    {
        var rows = await _uow.QuerySpAsync<string>(
            "dbo.usp_Users_GetPendingSeedUserNames",
            new { Placeholder = placeholder },
            cancellationToken);

        return rows.ToList();
    }

    private async Task<User?> LoadSingleAsync(
        string storedProcedure, object parameters, CancellationToken cancellationToken)
    {
        await using var grid = await _uow.QueryMultipleSpAsync(storedProcedure, parameters, cancellationToken);

        var user = await grid.ReadFirstOrDefaultAsync<User>();

        if (user is null)
        {
            return null;
        }

        user.Roles = (await grid.ReadAsync<string>()).ToList();
        return user;
    }

    private sealed class UserRoleRow
    {
        public int UserId { get; init; }
        public string Code { get; init; } = string.Empty;
    }
}
