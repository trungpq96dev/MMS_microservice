using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.Identity;

/// <summary>Quản trị người dùng (Master User, spec 2.2, 3.3).</summary>
[Route("api/users")]
/* Mặc định là quyền ĐỌC. Mỗi hành động ghi tự khai quyền của nó ở dưới: một
   policy chung cho cả controller biến Users.View thành chìa khóa vạn năng,
   kể cả cửa reset mật khẩu của Admin (C16). */
[Authorize(Policy = Policies.UserRead)]
public sealed class UsersController : ApiControllerBase
{
    private readonly UserManagementService _users;

    public UsersController(UserManagementService users) => _users = users;

    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<UserAdminDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<UserAdminDto>>> SearchAsync(
        [FromQuery] PagedQuery query,
        [FromQuery] UserFilter filter,
        CancellationToken cancellationToken) =>
        Ok(await _users.SearchUsersAsync(query, filter, cancellationToken));

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(UserAdminDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UserAdminDto>> GetAsync(int id, CancellationToken cancellationToken) =>
        Ok(await _users.GetUserAsync(id, cancellationToken));

    [HttpPost]
    [Authorize(Policy = Policies.UserCreate)]
    [ProducesResponseType(typeof(UserAdminDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<UserAdminDto>> CreateAsync(
        [FromBody] CreateUserRequest request, CancellationToken cancellationToken)
    {
        var created = await _users.CreateUserAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetAsync), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = Policies.UserUpdate)]
    [ProducesResponseType(typeof(UserAdminDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<UserAdminDto>> UpdateAsync(
        int id, [FromBody] UpdateUserRequest request, CancellationToken cancellationToken) =>
        Ok(await _users.UpdateUserAsync(id, request, cancellationToken));

    [HttpPost("{id:int}/activate")]
    [Authorize(Policy = Policies.UserUpdate)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ActivateAsync(int id, CancellationToken cancellationToken)
    {
        await _users.SetUserActiveAsync(id, true, cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:int}/deactivate")]
    [Authorize(Policy = Policies.UserUpdate)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeactivateAsync(int id, CancellationToken cancellationToken)
    {
        await _users.SetUserActiveAsync(id, false, cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:int}/reset-password")]
    [Authorize(Policy = Policies.UserUpdate)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ResetPasswordAsync(
        int id, [FromBody] ResetUserPasswordRequest request, CancellationToken cancellationToken)
    {
        await _users.ResetPasswordAsync(id, request, cancellationToken);
        return NoContent();
    }
}
