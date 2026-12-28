using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.MasterData.Features.Departments;

/// <summary>Phòng ban (spec 3.3, 18 - Master Data).</summary>
[Route("api/departments")]
public sealed class DepartmentsController : ApiControllerBase
{
    /* E35: quyền sửa dùng chính mã *.Create.

       Mã *.Update của các màn danh mục này chưa bao giờ tồn tại trong
       dbo.Permissions, nên policy ấy không ai đạt được: thêm mới thì được,
       sửa thì 403 — kể cả Admin. Dùng lại mã Create là đúng với cách demo
       đang phân quyền (ai thêm được thì sửa được) và không phải seed thêm
       quyền mới cho mọi role. */
    private readonly DepartmentService _organization;

    public DepartmentsController(DepartmentService organization) => _organization = organization;

    [HttpGet]
    [Authorize(Policy = Policies.MasterDataRead)]
    [ProducesResponseType(typeof(PagedResult<DepartmentDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<DepartmentDto>>> SearchAsync(
        [FromQuery] PagedQuery query, CancellationToken cancellationToken) =>
        Ok(await _organization.SearchDepartmentsAsync(query, cancellationToken));

    [HttpGet("{id:int}")]
    [Authorize(Policy = Policies.MasterDataRead)]
    [ProducesResponseType(typeof(DepartmentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DepartmentDto>> GetAsync(int id, CancellationToken cancellationToken) =>
        Ok(await _organization.GetDepartmentAsync(id, cancellationToken));

    [HttpPost]
    [Authorize(Policy = "Departments.Create")]
    [ProducesResponseType(typeof(DepartmentDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<DepartmentDto>> CreateAsync(
        [FromBody] CreateDepartmentRequest request, CancellationToken cancellationToken)
    {
        var created = await _organization.CreateDepartmentAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetAsync), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = "Departments.Create")]
    [ProducesResponseType(typeof(DepartmentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<DepartmentDto>> UpdateAsync(
        int id, [FromBody] UpdateDepartmentRequest request, CancellationToken cancellationToken) =>
        Ok(await _organization.UpdateDepartmentAsync(id, request, cancellationToken));
}
