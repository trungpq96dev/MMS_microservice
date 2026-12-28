using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.Warehouse.Features.Receiving;

/// <summary>Quản lý danh sách phiếu nhận hàng (Header &amp; Details).</summary>
[ApiController]
[Route("api/goods-receipts")]
[Authorize(Policy = Policies.PurchaseOrderRead)]
[Produces("application/json")]
public sealed class GoodsReceiptsController : ControllerBase
{
    private readonly ReceivingService _receiving;

    public GoodsReceiptsController(ReceivingService receiving) => _receiving = receiving;

    /// <summary>Danh sách phiếu nhận hàng (Header) kèm KPI và lọc theo kho / NCC / thời gian.</summary>
    [HttpGet]
    public async Task<ActionResult<GoodsReceiptSearchResultDto>> SearchAsync(
        [FromQuery] PagedQuery query,
        [FromQuery] GoodsReceiptFilter filter,
        CancellationToken cancellationToken) =>
        Ok(await _receiving.SearchReceiptsAsync(query, filter, cancellationToken));

    /// <summary>Chi tiết một phiếu nhận hàng (Header + Details theo lô + Kiện QR đã quét).</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<GoodsReceiptDetailDto>> GetAsync(
        int id, CancellationToken cancellationToken) =>
        Ok(await _receiving.GetReceiptDetailAsync(id, cancellationToken));
}
