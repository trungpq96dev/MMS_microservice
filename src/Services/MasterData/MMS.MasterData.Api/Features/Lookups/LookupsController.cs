using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.MasterData.Features.Lookups;

/// <summary>Danh mục nhỏ để đổ dropdown trên Frontend (spec 3.3).</summary>
[Route("api/lookups")]
[Authorize(Policy = Policies.MasterDataRead)]
public sealed class LookupsController : ApiControllerBase
{
    private readonly LookupService _lookups;

    public LookupsController(LookupService lookups) => _lookups = lookups;

    [HttpGet("material-categories")]
    [ProducesResponseType(typeof(IReadOnlyList<LookupItemDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<LookupItemDto>>> CategoriesAsync(
        CancellationToken cancellationToken) =>
        Ok(await _lookups.GetCategoriesAsync(cancellationToken));

    [HttpGet("units-of-measure")]
    [ProducesResponseType(typeof(IReadOnlyList<LookupItemDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<LookupItemDto>>> UnitsAsync(
        CancellationToken cancellationToken) =>
        Ok(await _lookups.GetUnitsOfMeasureAsync(cancellationToken));

    [HttpGet("suppliers")]
    [ProducesResponseType(typeof(IReadOnlyList<LookupItemDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<LookupItemDto>>> SuppliersAsync(
        CancellationToken cancellationToken) =>
        Ok(await _lookups.GetSuppliersAsync(cancellationToken));

    /// <summary>Cấu hình nghiệp vụ (timeout claim, tolerance SAP...) cho Frontend hiển thị đúng.</summary>
    [HttpGet("system-config")]
    [ProducesResponseType(typeof(IReadOnlyDictionary<string, string>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyDictionary<string, string>>> SystemConfigAsync(
        CancellationToken cancellationToken) =>
        Ok(await _lookups.GetSystemConfigAsync(cancellationToken));
}
