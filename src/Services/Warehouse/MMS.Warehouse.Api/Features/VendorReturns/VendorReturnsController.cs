using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.Warehouse.Features.VendorReturns;

/// <summary>Trả hàng lỗi về Nhà cung cấp (Return to Vendor - RTV) — Phase 3.</summary>
[Route("api/vendor-returns")]
public sealed class VendorReturnsController : ApiControllerBase
{
    private readonly VendorReturnService _service;

    public VendorReturnsController(VendorReturnService service) => _service = service;

    [HttpGet]
    [Authorize(Policy = Policies.VendorReturnsView)]
    public async Task<ActionResult<IReadOnlyList<VendorReturnListItemDto>>> SearchAsync(
        [FromQuery] int? warehouseId,
        [FromQuery] int? supplierId,
        [FromQuery] string? status,
        CancellationToken ct) =>
        Ok(await _service.SearchAsync(warehouseId, supplierId, status, ct));

    [HttpGet("{id:int}")]
    [Authorize(Policy = Policies.VendorReturnsView)]
    public async Task<ActionResult<VendorReturnDetailDto>> GetByIdAsync(int id, CancellationToken ct) =>
        Ok(await _service.GetByIdAsync(id, ct));

    [HttpPost]
    [Authorize(Policy = Policies.VendorReturnsCreate)]
    public async Task<ActionResult<VendorReturnDetailDto>> CreateAsync(
        [FromBody] CreateVendorReturnInput input, CancellationToken ct) =>
        Ok(await _service.CreateAsync(input, ct));

    [HttpPost("{id:int}/approve")]
    [Authorize(Policy = Policies.VendorReturnsApprove)]
    public async Task<ActionResult<object>> ApproveAsync(int id, CancellationToken ct)
    {
        await _service.ApproveAsync(id, ct);
        return Ok(new { id, status = "Approved" });
    }

    [HttpPost("{id:int}/dispatch")]
    [Authorize(Policy = Policies.VendorReturnsDispatch)]
    public async Task<ActionResult<object>> DispatchAsync(int id, CancellationToken ct)
    {
        var status = await _service.DispatchAsync(id, ct);
        return Ok(new { id, status });
    }

    [HttpPost("{id:int}/complete")]
    [Authorize(Policy = Policies.VendorReturnsApprove)]
    public async Task<ActionResult<object>> CompleteAsync(int id, CancellationToken ct)
    {
        await _service.CompleteAsync(id, ct);
        return Ok(new { id, status = "Completed" });
    }

    [HttpPost("{id:int}/cancel")]
    [Authorize(Policy = Policies.VendorReturnsCreate)]
    public async Task<ActionResult<object>> CancelAsync(int id, CancellationToken ct)
    {
        await _service.CancelAsync(id, ct);
        return Ok(new { id, status = "Cancelled" });
    }
}
