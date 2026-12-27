using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.Identity;

/// <summary>Quản trị Vai trò &amp; Ma trận Phân quyền động (System -&gt; Roles &amp; Permissions).</summary>
[Route("api/roles")]
public sealed class RolesController : ApiControllerBase
{
    private readonly UserManagementService _users;

    public RolesController(UserManagementService users) => _users = users;

    [HttpGet]
    [Authorize(Policy = Policies.UserManage)]
    [ProducesResponseType(typeof(IReadOnlyList<RoleMasterDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<RoleMasterDto>>> ListAsync(CancellationToken cancellationToken) =>
        Ok(await _users.ListRolesAsync(cancellationToken));

    /// <summary>Danh sách toàn bộ quyền Menu &amp; Nút bấm trong hệ thống để dựng ma trận phân quyền.</summary>
    [HttpGet("permissions")]
    [Authorize(Policy = Policies.UserManage)]
    [ProducesResponseType(typeof(IReadOnlyList<PermissionItemDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<PermissionItemDto>>> ListPermissionsAsync(
        CancellationToken cancellationToken) =>
        Ok(await _users.ListPermissionsAsync(cancellationToken));

    /// <summary>Tạo vai trò mới kèm ma trận quyền động.</summary>
    [HttpPost]
    [Authorize(Policy = "Roles.Create")]
    [ProducesResponseType(typeof(RoleMasterDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<RoleMasterDto>> CreateAsync(
        [FromBody] CreateRoleRequest request, CancellationToken cancellationToken)
    {
        var created = await _users.CreateRoleAsync(request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    /// <summary>Cập nhật thông tin và/hoặc ma trận phân quyền (Menu + Nút bấm) của vai trò.</summary>
    [HttpPut("{id:int}")]
    [Authorize(Policy = "Roles.Update")]
    [ProducesResponseType(typeof(RoleMasterDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RoleMasterDto>> UpdateAsync(
        int id, [FromBody] UpdateRoleRequest request, CancellationToken cancellationToken) =>
        Ok(await _users.UpdateRoleAsync(id, request, cancellationToken));
}
