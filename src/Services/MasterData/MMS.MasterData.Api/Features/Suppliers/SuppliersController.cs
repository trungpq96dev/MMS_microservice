using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.MasterData.Features.Suppliers;

/// <summary>Danh mục nhà cung cấp (Master Supplier, spec 3.3).</summary>
[Route("api/suppliers")]
public sealed class SuppliersController : ApiControllerBase
{
    /* E35: quyền sửa dùng chính mã *.Create.

       Mã *.Update của các màn danh mục này chưa bao giờ tồn tại trong
       dbo.Permissions, nên policy ấy không ai đạt được: thêm mới thì được,
       sửa thì 403 — kể cả Admin. Dùng lại mã Create là đúng với cách demo
       đang phân quyền (ai thêm được thì sửa được) và không phải seed thêm
       quyền mới cho mọi role. */
    private readonly SupplierService _catalog;

    public SuppliersController(SupplierService catalog) => _catalog = catalog;

    [HttpGet]
    [Authorize(Policy = Policies.MasterDataRead)]
    [ProducesResponseType(typeof(PagedResult<SupplierDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<SupplierDto>>> SearchAsync(
        [FromQuery] PagedQuery query,
        [FromQuery] SupplierFilter filter,
        CancellationToken cancellationToken) =>
        Ok(await _catalog.SearchSuppliersAsync(query, filter, cancellationToken));

    [HttpGet("{id:int}")]
    [Authorize(Policy = Policies.MasterDataRead)]
    [ProducesResponseType(typeof(SupplierDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SupplierDto>> GetAsync(int id, CancellationToken cancellationToken) =>
        Ok(await _catalog.GetSupplierAsync(id, cancellationToken));

    [HttpPost]
    [Authorize(Policy = "Suppliers.Create")]
    [ProducesResponseType(typeof(SupplierDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<SupplierDto>> CreateAsync(
        [FromBody] CreateSupplierRequest request, CancellationToken cancellationToken)
    {
        var created = await _catalog.CreateSupplierAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetAsync), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = "Suppliers.Create")]
    [ProducesResponseType(typeof(SupplierDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SupplierDto>> UpdateAsync(
        int id, [FromBody] UpdateSupplierRequest request, CancellationToken cancellationToken) =>
        Ok(await _catalog.UpdateSupplierAsync(id, request, cancellationToken));

    [HttpPost("{id:int}/activate")]
    [Authorize(Policy = "Suppliers.Create")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ActivateAsync(int id, CancellationToken cancellationToken)
    {
        await _catalog.SetSupplierActiveAsync(id, true, cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:int}/deactivate")]
    [Authorize(Policy = "Suppliers.Create")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeactivateAsync(int id, CancellationToken cancellationToken)
    {
        await _catalog.SetSupplierActiveAsync(id, false, cancellationToken);
        return NoContent();
    }
}
