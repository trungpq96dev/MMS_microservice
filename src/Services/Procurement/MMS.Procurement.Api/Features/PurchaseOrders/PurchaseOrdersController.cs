using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.Procurement.Features.PurchaseOrders;

/// <summary>Đơn mua hàng (spec 9.1, 9.2).</summary>
[ApiController]
[Route("api/purchase-orders")]
[Authorize(Policy = Policies.PurchaseOrderRead)]
[Produces("application/json")]
public sealed class PurchaseOrdersController : ControllerBase
{
    private readonly PurchaseOrderService _orders;

    public PurchaseOrdersController(PurchaseOrderService orders) => _orders = orders;

    /// <summary>Danh sách đơn mua, lọc theo trạng thái, kho và người tạo.</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<PurchaseOrderListItemDto>>> SearchAsync(
        [FromQuery] PagedQuery query,
        [FromQuery] PurchaseOrderFilter filter,
        CancellationToken cancellationToken) =>
        Ok(await _orders.SearchAsync(query, filter, cancellationToken));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<PurchaseOrderDto>> GetAsync(
        int id, CancellationToken cancellationToken) =>
        Ok(await _orders.GetAsync(id, cancellationToken));

    /// <summary>Tra đơn theo mã, dùng khi quét PO QR trên tablet.</summary>
    [HttpGet("by-number/{poNumber}")]
    public async Task<ActionResult<PurchaseOrderDto>> GetByNumberAsync(
        string poNumber, CancellationToken cancellationToken) =>
        Ok(await _orders.GetByNumberAsync(poNumber, cancellationToken));

    [HttpPost]
    [Authorize(Policy = Policies.PurchaseOrderWrite)]
    public async Task<ActionResult<PurchaseOrderDto>> CreateAsync(
        [FromBody] SavePurchaseOrderRequest request, CancellationToken cancellationToken)
    {
        var created = await _orders.CreateAsync(request, cancellationToken);

        return CreatedAtAction(nameof(GetAsync), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = Policies.PurchaseOrderWrite)]
    public async Task<ActionResult<PurchaseOrderDto>> UpdateAsync(
        int id,
        [FromBody] SavePurchaseOrderRequest request,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        CancellationToken cancellationToken) =>
        Ok(await _orders.UpdateAsync(id, request, ParseRowVersion(ifMatch), cancellationToken));

    [HttpPost("{id:int}/submit")]
    [Authorize(Policy = Policies.PurchaseOrderWrite)]
    public async Task<ActionResult<PurchaseOrderDto>> SubmitAsync(
        int id, CancellationToken cancellationToken) =>
        Ok(await _orders.SubmitAsync(id, cancellationToken));

    /// <summary>Gửi đơn cho nhà cung cấp và sinh QR kiện (spec 9.1).</summary>
    [HttpPost("{id:int}/send")]
    [Authorize(Policy = Policies.PurchaseOrderWrite)]
    public async Task<ActionResult<PurchaseOrderDto>> SendAsync(
        int id, CancellationToken cancellationToken) =>
        Ok(await _orders.SendAsync(id, cancellationToken));

    /// <summary>Gửi lại thư đặt hàng kèm tem QR cho nhà cung cấp.</summary>
    [HttpPost("{id:int}/resend-email")]
    [Authorize(Policy = Policies.PurchaseOrderWrite)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ResendEmailAsync(int id, CancellationToken cancellationToken)
    {
        await _orders.ResendEmailAsync(id, cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:int}/cancel")]
    [Authorize(Policy = Policies.PurchaseOrderWrite)]
    public async Task<ActionResult<PurchaseOrderDto>> CancelAsync(
        int id,
        [FromBody] CancelPurchaseOrderRequest request,
        CancellationToken cancellationToken) =>
        Ok(await _orders.CancelAsync(id, request.Reason, cancellationToken));

    /// <summary>
    /// If-Match mang RowVersion dạng base64. Thiếu hoặc sai định dạng thì từ
    /// chối ngay: ghi đè mà không biết mình ghi đè lên gì là cách mất dữ liệu.
    /// </summary>
    private static byte[] ParseRowVersion(string? ifMatch)
    {
        if (string.IsNullOrWhiteSpace(ifMatch))
        {
            throw new BusinessRuleException(
                ErrorCodes.ValidationFailed,
                "Missing If-Match header. Reload the purchase order to obtain the latest rowVersion.");
        }

        var value = ifMatch.Trim().Trim('"');

        try
        {
            return Convert.FromBase64String(value);
        }
        catch (FormatException)
        {
            throw new BusinessRuleException(
                ErrorCodes.ValidationFailed, "Invalid If-Match header format.");
        }
    }
}
