using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.MasterData;

/// <summary>Danh mục đơn vị tính (Master Unit of Measure, spec 3.3).</summary>
[Route("api/units-of-measure")]
public sealed class UnitsOfMeasureController : ApiControllerBase
{
    /* E35: quyền sửa dùng chính mã *.Create.

       Mã *.Update của các màn danh mục này chưa bao giờ tồn tại trong
       dbo.Permissions, nên policy ấy không ai đạt được: thêm mới thì được,
       sửa thì 403 — kể cả Admin. Dùng lại mã Create là đúng với cách demo
       đang phân quyền (ai thêm được thì sửa được) và không phải seed thêm
       quyền mới cho mọi role. */
    private readonly MasterCatalogService _catalog;

    public UnitsOfMeasureController(MasterCatalogService catalog) => _catalog = catalog;

    [HttpGet]
    [Authorize(Policy = Policies.MasterDataRead)]
    [ProducesResponseType(typeof(IReadOnlyList<UnitOfMeasureDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<UnitOfMeasureDto>>> ListAsync(CancellationToken cancellationToken) =>
        Ok(await _catalog.ListUnitsAsync(cancellationToken));

    [HttpPost]
    [Authorize(Policy = "Uoms.Create")]
    [ProducesResponseType(typeof(UnitOfMeasureDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<UnitOfMeasureDto>> CreateAsync(
        [FromBody] CreateUnitOfMeasureRequest request, CancellationToken cancellationToken)
    {
        var created = await _catalog.CreateUnitAsync(request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = "Uoms.Create")]
    [ProducesResponseType(typeof(UnitOfMeasureDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UnitOfMeasureDto>> UpdateAsync(
        int id, [FromBody] UpdateUnitOfMeasureRequest request, CancellationToken cancellationToken) =>
        Ok(await _catalog.UpdateUnitAsync(id, request, cancellationToken));
}
