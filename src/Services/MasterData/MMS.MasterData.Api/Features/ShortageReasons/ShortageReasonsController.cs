using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.MasterData.Features.ShortageReasons;

/// <summary>
/// Master lý do thiếu hàng. Combobox Reason trên màn Picking (Issuing) và
/// Receiving đọc từ đây, nên mọi role vận hành kho đều được quyền xem.
/// </summary>
[Route("api/shortage-reasons")]
public sealed class ShortageReasonsController : ApiControllerBase
{
    private readonly ShortageReasonService _catalog;

    public ShortageReasonsController(ShortageReasonService catalog) => _catalog = catalog;

    /// <summary>Toàn bộ danh mục, kể cả dòng đã ngừng dùng (màn Master).</summary>
    [HttpGet]
    [Authorize(Policy = Policies.MasterDataRead)]
    [ProducesResponseType(typeof(IReadOnlyList<ShortageReasonDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ShortageReasonDto>>> ListAsync(
        CancellationToken cancellationToken) =>
        Ok(await _catalog.ListShortageReasonsAsync(cancellationToken));

    /// <summary>Chỉ lý do đang bật, lọc theo phạm vi - dùng cho combobox tablet.</summary>
    [HttpGet("active")]
    [Authorize(Policy = Policies.MasterDataRead)]
    [ProducesResponseType(typeof(IReadOnlyList<ShortageReasonDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ShortageReasonDto>>> ListActiveAsync(
        [FromQuery] string? scope, CancellationToken cancellationToken) =>
        Ok(await _catalog.ListActiveShortageReasonsAsync(scope, cancellationToken));

    [HttpPost]
    [Authorize(Policy = "ShortageReasons.Create")]
    [ProducesResponseType(typeof(ShortageReasonDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ShortageReasonDto>> CreateAsync(
        [FromBody] CreateShortageReasonRequest request, CancellationToken cancellationToken)
    {
        var created = await _catalog.CreateShortageReasonAsync(request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = "ShortageReasons.Update")]
    [ProducesResponseType(typeof(ShortageReasonDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ShortageReasonDto>> UpdateAsync(
        int id, [FromBody] UpdateShortageReasonRequest request, CancellationToken cancellationToken) =>
        Ok(await _catalog.UpdateShortageReasonAsync(id, request, cancellationToken));
}
