using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.Warehouse.Features.Stocktakes;

/// <summary>Kiểm kê định kỳ (Cycle Count / Stocktake) &amp; Điều chỉnh tồn kho — Phase 5.</summary>
[Route("api/stocktakes")]
public sealed class StocktakesController : ApiControllerBase
{
    private readonly StocktakeService _service;

    public StocktakesController(StocktakeService service) => _service = service;

    [HttpGet]
    [Authorize(Policy = Policies.StocktakeView)]
    public async Task<ActionResult<IReadOnlyList<StocktakeSessionDto>>> SearchAsync(
        [FromQuery] int? warehouseId,
        [FromQuery] string? status,
        CancellationToken ct) =>
        Ok(await _service.SearchAsync(warehouseId, status, ct));

    [HttpGet("{id:int}")]
    [Authorize(Policy = Policies.StocktakeView)]
    public async Task<ActionResult<StocktakeDetailDto>> GetByIdAsync(int id, CancellationToken ct) =>
        Ok(await _service.GetByIdAsync(id, ct));

    [HttpPost]
    [Authorize(Policy = Policies.StocktakeCount)]
    public async Task<ActionResult<StocktakeDetailDto>> CreateAsync(
        [FromBody] CreateStocktakeRequest req, CancellationToken ct) =>
        Ok(await _service.CreateAsync(req, ct));

    [HttpPost("lines/{lineId:int}/count")]
    [Authorize(Policy = Policies.StocktakeCount)]
    public async Task<ActionResult<object>> RecordCountAsync(
        int lineId, [FromBody] RecordStocktakeCountRequest req, CancellationToken ct)
    {
        var updated = await _service.RecordCountAsync(lineId, req, ct);
        return Ok(new { lineId, updated });
    }

    [HttpPost("{id:int}/submit")]
    [Authorize(Policy = Policies.StocktakeCount)]
    public async Task<ActionResult<object>> SubmitAsync(int id, CancellationToken ct)
    {
        await _service.SubmitAsync(id, ct);
        return Ok(new { id, status = "PendingApproval" });
    }

    [HttpPost("{id:int}/approve")]
    [Authorize(Policy = Policies.StocktakeApprove)]
    public async Task<ActionResult<object>> ApproveAsync(int id, CancellationToken ct)
    {
        var status = await _service.ApproveAsync(id, ct);
        return Ok(new { id, status });
    }

    [HttpPost("{id:int}/cancel")]
    [Authorize(Policy = Policies.StocktakeCount)]
    public async Task<ActionResult<object>> CancelAsync(int id, CancellationToken ct)
    {
        await _service.CancelAsync(id, ct);
        return Ok(new { id, status = "Cancelled" });
    }
}
