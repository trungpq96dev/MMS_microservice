using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.MasterData.Features.Warehouses;

/// <summary>Kho và vị trí lưu trữ (spec 2.1, 18 - Master Data).</summary>
[Route("api/warehouses")]
public sealed class WarehousesController : ApiControllerBase
{
    /* E35: quyền sửa dùng chính mã *.Create.

       Mã *.Update của các màn danh mục này chưa bao giờ tồn tại trong
       dbo.Permissions, nên policy ấy không ai đạt được: thêm mới thì được,
       sửa thì 403 — kể cả Admin. Dùng lại mã Create là đúng với cách demo
       đang phân quyền (ai thêm được thì sửa được) và không phải seed thêm
       quyền mới cho mọi role. */
    private readonly WarehouseService _organization;

    public WarehousesController(WarehouseService organization) => _organization = organization;

    [HttpGet]
    [Authorize(Policy = Policies.MasterDataRead)]
    [ProducesResponseType(typeof(PagedResult<WarehouseDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<WarehouseDto>>> SearchAsync(
        [FromQuery] PagedQuery query, CancellationToken cancellationToken) =>
        Ok(await _organization.SearchWarehousesAsync(query, cancellationToken));

    [HttpGet("{id:int}")]
    [Authorize(Policy = Policies.MasterDataRead)]
    [ProducesResponseType(typeof(WarehouseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<WarehouseDto>> GetAsync(int id, CancellationToken cancellationToken) =>
        Ok(await _organization.GetWarehouseAsync(id, cancellationToken));

    [HttpPost]
    [Authorize(Policy = "Warehouses.Create")]
    [ProducesResponseType(typeof(WarehouseDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<WarehouseDto>> CreateAsync(
        [FromBody] CreateWarehouseRequest request, CancellationToken cancellationToken)
    {
        var created = await _organization.CreateWarehouseAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetAsync), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = "Warehouses.Create")]
    [ProducesResponseType(typeof(WarehouseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<WarehouseDto>> UpdateAsync(
        int id, [FromBody] UpdateWarehouseRequest request, CancellationToken cancellationToken) =>
        Ok(await _organization.UpdateWarehouseAsync(id, request, cancellationToken));

    /// <summary>Danh sách vị trí (bin) của một kho.</summary>
    [HttpGet("{id:int}/bins")]
    [Authorize(Policy = Policies.MasterDataRead)]
    [ProducesResponseType(typeof(IReadOnlyList<WarehouseBinDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<WarehouseBinDto>>> GetBinsAsync(
        int id, CancellationToken cancellationToken) =>
        Ok(await _organization.GetBinsAsync(id, cancellationToken));

    /// <summary>Thêm vị trí mới vào kho.</summary>
    [HttpPost("{id:int}/bins")]
    [Authorize(Policy = "Warehouses.Create")]
    [ProducesResponseType(typeof(WarehouseBinDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<WarehouseBinDto>> CreateBinAsync(
        int id, [FromBody] CreateWarehouseBinRequest request, CancellationToken cancellationToken)
    {
        var created = await _organization.CreateBinAsync(id, request, cancellationToken);
        return CreatedAtAction(nameof(GetBinsAsync), new { id }, created);
    }
}
