using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.MasterData.Features.Categories;

/// <summary>Danh mục nhóm vật tư (Master Material Category, spec 3.3).</summary>
[Route("api/material-categories")]
public sealed class MaterialCategoriesController : ApiControllerBase
{
    /* E35: quyền sửa dùng chính mã *.Create.

       Mã *.Update của các màn danh mục này chưa bao giờ tồn tại trong
       dbo.Permissions, nên policy ấy không ai đạt được: thêm mới thì được,
       sửa thì 403 — kể cả Admin. Dùng lại mã Create là đúng với cách demo
       đang phân quyền (ai thêm được thì sửa được) và không phải seed thêm
       quyền mới cho mọi role. */
    private readonly CategoryService _catalog;

    public MaterialCategoriesController(CategoryService catalog) => _catalog = catalog;

    [HttpGet]
    [Authorize(Policy = Policies.MasterDataRead)]
    [ProducesResponseType(typeof(IReadOnlyList<MaterialCategoryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<MaterialCategoryDto>>> ListAsync(CancellationToken cancellationToken) =>
        Ok(await _catalog.ListCategoriesAsync(cancellationToken));

    [HttpPost]
    [Authorize(Policy = "Categories.Create")]
    [ProducesResponseType(typeof(MaterialCategoryDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<MaterialCategoryDto>> CreateAsync(
        [FromBody] CreateMaterialCategoryRequest request, CancellationToken cancellationToken)
    {
        var created = await _catalog.CreateCategoryAsync(request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = "Categories.Create")]
    [ProducesResponseType(typeof(MaterialCategoryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MaterialCategoryDto>> UpdateAsync(
        int id, [FromBody] UpdateMaterialCategoryRequest request, CancellationToken cancellationToken) =>
        Ok(await _catalog.UpdateCategoryAsync(id, request, cancellationToken));
}
