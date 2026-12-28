using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.Procurement.Features.InboundRequests;

/// <summary>Yêu cầu nhập kho (Inbound Requests) đối xứng với Yêu cầu xuất.</summary>
[ApiController]
[Route("api/inbound-requests")]
[Authorize(Policy = Policies.RequestRead)]
[Produces("application/json")]
public sealed class InboundRequestsController : ControllerBase
{
    private readonly InboundRequestService       _service;

    public InboundRequestsController(InboundRequestService service)
    {
        _service       = service;
    }

    [HttpGet]
    public async Task<ActionResult<PagedResult<InboundRequestListItemDto>>> SearchAsync(
        [FromQuery] PagedQuery query,
        [FromQuery] InboundRequestFilter filter,
        CancellationToken cancellationToken) =>
        Ok(await _service.SearchAsync(query, filter, cancellationToken));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<InboundRequestDetailDto>> GetAsync(
        int id, CancellationToken cancellationToken) =>
        Ok(await _service.GetByIdAsync(id, cancellationToken));

    [HttpPost]
    [Authorize(Policy = Policies.InboundRequestCreate)]
    public async Task<ActionResult<InboundRequestDetailDto>> CreateAsync(
        [FromBody] SaveInboundRequestInput input, CancellationToken cancellationToken)
    {
        var created = await _service.CreateAsync(input, cancellationToken);
        return CreatedAtAction(nameof(GetAsync), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = Policies.InboundRequestCreate)]
    public async Task<ActionResult<InboundRequestDetailDto>> UpdateAsync(
        int id, [FromBody] SaveInboundRequestInput input, CancellationToken cancellationToken) =>
        Ok(await _service.UpdateAsync(id, input, cancellationToken));

    [HttpPost("{id:int}/submit")]
    [Authorize(Policy = Policies.InboundRequestCreate)]
    public async Task<ActionResult<InboundRequestDetailDto>> SubmitAsync(
        int id, CancellationToken cancellationToken) =>
        Ok(await _service.SubmitAsync(id, cancellationToken));

    /// <summary>Gửi phiếu nhập cho NCC (Submitted -> Sent): sinh QR Expected &amp; xếp hàng email.</summary>
    [HttpPost("{id:int}/send")]
    [Authorize(Policy = Policies.InboundRequestCreate)]
    public async Task<ActionResult<InboundRequestDetailDto>> SendAsync(
        int id, CancellationToken cancellationToken) =>
        Ok(await _service.SendAsync(id, cancellationToken));

    [HttpPost("{id:int}/cancel")]
    [Authorize(Policy = Policies.InboundRequestCreate)]
    public async Task<ActionResult<InboundRequestDetailDto>> CancelAsync(
        int id, [FromBody] InboundDecisionInput input, CancellationToken cancellationToken) =>
        Ok(await _service.CancelAsync(id, input.Comment, cancellationToken));

}
