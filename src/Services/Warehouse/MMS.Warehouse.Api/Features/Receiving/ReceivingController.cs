using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.Warehouse.Features.Receiving;

/// <summary>
/// Nhận hàng vào kho trên tablet (spec 9.3).
///
/// Quét và chốt tách làm hai bước: quét ghi lại những gì đếm được, chốt mới ghi
/// tồn kho, lô và sổ cái.
/// </summary>
[ApiController]
[Route("api/receiving")]
[Authorize(Policy = Policies.Receiving)]
[Produces("application/json")]
public sealed class ReceivingController : ControllerBase
{
    private readonly ReceivingService            _receiving;
    private readonly ReceivingDiscrepancyService _discrepancies;

    public ReceivingController(ReceivingService receiving, ReceivingDiscrepancyService discrepancies)
    {
        _receiving     = receiving;
        _discrepancies = discrepancies;
    }

    /// <summary>Danh sách PO đang chờ nhận hàng (Sent / PartiallyReceived).</summary>
    [HttpGet("pending-orders")]
    public async Task<ActionResult<IReadOnlyList<PendingReceivingOrderDto>>> GetPendingOrdersAsync(
        [FromQuery] int? warehouseId, CancellationToken cancellationToken) =>
        Ok(await _receiving.GetPendingOrdersAsync(warehouseId, cancellationToken));

    /// <summary>Quét PO QR để mở màn hình nhận hàng của đơn.</summary>
    [HttpGet("by-number/{poNumber}")]
    public async Task<ActionResult<ReceivingBoardDto>> ResolveAsync(
        string poNumber, CancellationToken cancellationToken) =>
        Ok(await _receiving.ResolveByNumberAsync(poNumber, cancellationToken));

    [HttpGet("{purchaseOrderId:int}")]
    public async Task<ActionResult<ReceivingBoardDto>> GetBoardAsync(
        int purchaseOrderId, CancellationToken cancellationToken) =>
        Ok(await _receiving.GetBoardAsync(purchaseOrderId, cancellationToken));

    /// <summary>Quét một kiện đã sinh QR từ lúc gửi đơn.</summary>
    [HttpPost("{purchaseOrderId:int}/scan-package")]
    public async Task<ActionResult<ReceivingBoardDto>> ScanPackageAsync(
        int purchaseOrderId,
        [FromBody] ScanReceivingPackageRequest request,
        CancellationToken cancellationToken) =>
        Ok(await _receiving.ScanPackageAsync(purchaseOrderId, request, cancellationToken));

    /// <summary>Quét mã vật tư: cộng một size (vật tư chia kiện) hoặc một đơn vị.</summary>
    [HttpPost("{purchaseOrderId:int}/scan-part")]
    public async Task<ActionResult<ReceivingBoardDto>> ScanPartAsync(
        int purchaseOrderId,
        [FromBody] ScanPartRequest request,
        CancellationToken cancellationToken) =>
        Ok(await _receiving.ScanPartAsync(purchaseOrderId, request, cancellationToken));

    /// <summary>Nhận số lượng lẻ cho vật tư không bắt buộc chia kiện.</summary>
    [HttpPost("{purchaseOrderId:int}/loose-quantity")]
    public async Task<ActionResult<ReceivingBoardDto>> ReceiveLooseAsync(
        int purchaseOrderId,
        [FromBody] ReceiveLooseRequest request,
        CancellationToken cancellationToken) =>
        Ok(await _receiving.ReceiveLooseAsync(purchaseOrderId, request, cancellationToken));

    /// <summary>Hủy một lần quét chưa chốt vào phiếu nhận.</summary>
    [HttpPost("{purchaseOrderId:int}/scans/{scanId:int}/void")]
    public async Task<ActionResult<ReceivingBoardDto>> VoidScanAsync(
        int purchaseOrderId,
        int scanId,
        [FromBody] VoidScanRequest request,
        CancellationToken cancellationToken) =>
        Ok(await _receiving.VoidScanAsync(purchaseOrderId, scanId, request.Reason, cancellationToken));

    /// <summary>Chốt những gì đã quét thành phiếu nhập kho.</summary>
    /// <summary>Chọn / bỏ chọn lý do nhận thiếu cho một dòng (master Shortage Reasons).</summary>
    [HttpPost("{purchaseOrderId:int}/lines/{detailId:int}/shortage-reason")]
    public async Task<ActionResult<ReceivingBoardDto>> SetLineShortageReasonAsync(
        int purchaseOrderId,
        int detailId,
        [FromBody] SetReceivingLineShortageReasonRequest request,
        CancellationToken cancellationToken) =>
        Ok(await _receiving.SetLineShortageReasonAsync(
            purchaseOrderId, detailId, request, cancellationToken));

    /// <summary>Màn tablet: gõ thẳng số thực nhận cho một dòng.</summary>
    [HttpPost("{purchaseOrderId:int}/lines/{detailId:int}/actual-quantity")]
    [Authorize(Policy = Policies.Receiving)]
    public async Task<ActionResult<ReceivingBoardDto>> SetLineActualQuantityAsync(
        int purchaseOrderId, int detailId, SetReceivingLineActualQuantityRequest request,
        CancellationToken cancellationToken) =>
        Ok(await _receiving.SetLineActualQuantityAsync(purchaseOrderId, detailId, request, cancellationToken));

    [HttpPost("{purchaseOrderId:int}/confirm")]
    public async Task<ActionResult<GoodsReceiptDto>> ConfirmAsync(
        int purchaseOrderId,
        [FromBody] ConfirmReceivingRequest request,
        CancellationToken cancellationToken) =>
        Ok(await _receiving.ConfirmAsync(purchaseOrderId, request, cancellationToken));

    /// <summary>Danh sách sai lệch / hàng hỏng khi nhận PO.</summary>
    [HttpGet("{purchaseOrderId:int}/discrepancies")]
    public async Task<ActionResult<IReadOnlyList<ReceivingDiscrepancyDto>>> GetDiscrepanciesAsync(
        int purchaseOrderId, CancellationToken cancellationToken) =>
        Ok(await _discrepancies.GetBySourceAsync(ReceivingDiscrepancyService.SourcePurchaseOrder, purchaseOrderId, cancellationToken));

    /// <summary>Ghi nhận hàng hỏng / từ chối chất lượng khi nhận PO (không cộng tồn khả dụng).</summary>
    [HttpPost("{purchaseOrderId:int}/discrepancies")]
    public async Task<ActionResult<ReceivingDiscrepancyDto>> RecordDiscrepancyAsync(
        int purchaseOrderId,
        [FromBody] RecordReceivingDiscrepancyRequest request,
        CancellationToken cancellationToken) =>
        Ok(await _discrepancies.RecordForPurchaseOrderAsync(purchaseOrderId, request, cancellationToken));
}
