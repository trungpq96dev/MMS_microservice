using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.Warehouse.Features.Inventory;

/// <summary>Cảnh báo FEFO / Hết hạn, Tồn kho lâu ngày (Aging) &amp; Tách kiện lẻ — Phase 4.</summary>
[Route("api/inventory-alerts")]
public sealed class InventoryAlertsController : ApiControllerBase
{
    private readonly InventoryAlertsService _service;

    public InventoryAlertsController(InventoryAlertsService service) => _service = service;

    [HttpGet("expiry")]
    [Authorize(Policy = Policies.InventoryRead)]
    public async Task<ActionResult<IReadOnlyList<ExpiryAlertDto>>> GetExpiryAlertsAsync(
        [FromQuery] int? warehouseId,
        [FromQuery] int daysAhead = 30,
        CancellationToken ct = default) =>
        Ok(await _service.GetExpiryAlertsAsync(warehouseId, daysAhead, ct));

    [HttpGet("aging")]
    [Authorize(Policy = Policies.InventoryRead)]
    public async Task<ActionResult<IReadOnlyList<AgingStockDto>>> GetAgingReportAsync(
        [FromQuery] int? warehouseId,
        CancellationToken ct = default) =>
        Ok(await _service.GetAgingReportAsync(warehouseId, ct));

    [HttpPost("packages/{packageId:int}/split")]
    [Authorize(Policy = Policies.Picking)]
    public async Task<ActionResult<SplitPackageResultDto>> SplitPackageAsync(
        int packageId,
        [FromBody] SplitPackageRequest req,
        CancellationToken ct = default) =>
        Ok(await _service.SplitPackageAsync(packageId, req, ct));
}
