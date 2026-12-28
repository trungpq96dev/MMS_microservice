using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.Procurement.Features.PurchaseRequests;

/// <summary>Yêu cầu đặt hàng (Purchase Requests - PR).</summary>
[ApiController]
[Route("api/purchase-requests")]
[Authorize(Policy = Policies.PurchaseOrderRead)]
[Produces("application/json")]
public sealed class PurchaseRequestsController : ControllerBase
{
    private readonly PurchaseRequestService _service;

    public PurchaseRequestsController(PurchaseRequestService service) => _service = service;

    [HttpGet]
    public async Task<ActionResult<PagedResult<PurchaseRequestListItemDto>>> SearchAsync(
        [FromQuery] PagedQuery query,
        [FromQuery] PurchaseRequestFilter filter,
        CancellationToken cancellationToken) =>
        Ok(await _service.SearchAsync(query, filter, cancellationToken));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<PurchaseRequestDetailDto>> GetAsync(
        int id, CancellationToken cancellationToken) =>
        Ok(await _service.GetAsync(id, cancellationToken));

    [HttpPost]
    [Authorize(Policy = Policies.PurchaseRequestCreate)]
    public async Task<ActionResult<PurchaseRequestDetailDto>> CreateAsync(
        [FromBody] SavePurchaseRequestInput input, CancellationToken cancellationToken)
    {
        var created = await _service.CreateAsync(input, cancellationToken);
        return CreatedAtAction(nameof(GetAsync), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = Policies.PurchaseRequestCreate)]
    public async Task<ActionResult<PurchaseRequestDetailDto>> UpdateAsync(
        int id, [FromBody] SavePurchaseRequestInput input, CancellationToken cancellationToken) =>
        Ok(await _service.UpdateAsync(id, input, cancellationToken));

    [HttpPost("{id:int}/submit")]
    [Authorize(Policy = Policies.PurchaseRequestCreate)]
    public async Task<ActionResult<PurchaseRequestDetailDto>> SubmitAsync(
        int id, CancellationToken cancellationToken) =>
        Ok(await _service.SubmitAsync(id, cancellationToken));

    [HttpPost("{id:int}/approve")]
    [Authorize(Policy = Policies.PurchaseRequestApprove)]
    public async Task<ActionResult<PurchaseRequestDetailDto>> ApproveAsync(
        int id, CancellationToken cancellationToken) =>
        Ok(await _service.ApproveAsync(id, cancellationToken));

    [HttpPost("{id:int}/reject")]
    [Authorize(Policy = Policies.PurchaseRequestApprove)]
    public async Task<ActionResult<PurchaseRequestDetailDto>> RejectAsync(
        int id, [FromBody] RejectPurchaseRequestInput input, CancellationToken cancellationToken) =>
        Ok(await _service.RejectAsync(id, input.Reason, cancellationToken));

    [HttpPost("{id:int}/cancel")]
    [Authorize(Policy = Policies.PurchaseRequestCreate)]
    public async Task<ActionResult<PurchaseRequestDetailDto>> CancelAsync(
        int id, CancellationToken cancellationToken) =>
        Ok(await _service.CancelAsync(id, cancellationToken));

    /// <summary>Chuyển PR đã duyệt thành một hoặc nhiều Đơn mua hàng (PO) gom theo NCC.</summary>
    [HttpPost("{id:int}/convert-to-po")]
    [Authorize(Policy = Policies.PurchaseOrderWrite)]
    public async Task<ActionResult<IReadOnlyList<PurchaseOrderDto>>> ConvertToPoAsync(
        int id, [FromBody] ConvertPrToPoInput input, CancellationToken cancellationToken) =>
        Ok(await _service.ConvertToPurchaseOrdersAsync(id, input, cancellationToken));
}
