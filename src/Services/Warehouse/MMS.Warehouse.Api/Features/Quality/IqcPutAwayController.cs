using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.Warehouse.Features.Quality;

/// <summary>Kiểm tra chất lượng đầu vào (IQC) — Phase 2.</summary>
[Route("api/iqc")]
public sealed class IqcController : ApiControllerBase
{
    private readonly IqcPutAwayService _service;

    public IqcController(IqcPutAwayService service) => _service = service;

    [HttpGet]
    [Authorize(Policy = Policies.IqcView)]
    public async Task<ActionResult<IReadOnlyList<IqcInspectionDto>>> SearchAsync(
        [FromQuery] int? warehouseId,
        [FromQuery] string? status,
        CancellationToken ct) =>
        Ok(await _service.SearchIqcAsync(warehouseId, status, ct));

    [HttpPost]
    [Authorize(Policy = Policies.IqcInspect)]
    public async Task<ActionResult<object>> CreateAsync(
        [FromBody] CreateIqcRequest req, CancellationToken ct)
    {
        var id = await _service.CreateIqcAsync(req, ct);
        return Ok(new { id });
    }

    [HttpPost("{id:int}/complete")]
    [Authorize(Policy = Policies.IqcInspect)]
    public async Task<ActionResult<object>> CompleteAsync(
        int id, [FromBody] CompleteIqcRequest req, CancellationToken ct)
    {
        var status = await _service.CompleteIqcAsync(id, req, ct);
        return Ok(new { id, status });
    }
}

/// <summary>Cất hàng từ cửa nhận / QC vào Bin lưu trữ (Put-away) — Phase 2.</summary>
[Route("api/putaway")]
public sealed class PutAwayController : ApiControllerBase
{
    private readonly IqcPutAwayService _service;

    public PutAwayController(IqcPutAwayService service) => _service = service;

    [HttpGet]
    [Authorize(Policy = Policies.PutAwayView)]
    public async Task<ActionResult<IReadOnlyList<PutAwayTaskDto>>> SearchAsync(
        [FromQuery] int? warehouseId,
        [FromQuery] string? status,
        CancellationToken ct) =>
        Ok(await _service.SearchPutAwayAsync(warehouseId, status, ct));

    [HttpPost("{id:int}/complete")]
    [Authorize(Policy = Policies.PutAwayOperate)]
    public async Task<ActionResult<object>> CompleteAsync(
        int id, [FromBody] CompletePutAwayRequest req, CancellationToken ct)
    {
        var status = await _service.CompletePutAwayAsync(id, req, ct);
        return Ok(new { id, status });
    }
}
