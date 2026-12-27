using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.Warehousing;

/// <summary>
/// Lấy hàng trên tablet (spec 7).
///
/// Mọi endpoint trả về cả bảng picking, không chỉ kết quả của thao tác vừa rồi:
/// tablet trong kho thường ở mạng kém, và một lần gọi trả đủ màn hình thì rẻ
/// hơn ba lần gọi để vẽ lại nó.
/// </summary>
[ApiController]
[Route("api/picking")]
[Authorize]
[Produces("application/json")]
public sealed class PickingController : ControllerBase
{
    private readonly PickingService _picking;

    public PickingController(PickingService picking) => _picking = picking;

    /// <summary>Quét Request QR: xem yêu cầu nào, ai đang giữ (spec 7.2 bước 3).</summary>
    [HttpGet("resolve/{requestNumber}")]
    [Authorize(Policy = Policies.Picking)]
    public async Task<ActionResult<PickingBoardDto>> ResolveAsync(
        string requestNumber, CancellationToken cancellationToken) =>
        Ok(await _picking.ResolveByNumberAsync(requestNumber, cancellationToken));

    /// <summary>
    /// Hàng chờ lấy hàng của màn Picking (PC): phiếu đã GPS duyệt, chưa xuất
    /// xong, kèm tiến độ và người đang giữ phiếu.
    /// </summary>
    [HttpGet("queue")]
    [Authorize(Policy = Policies.Picking)]
    public async Task<ActionResult<IReadOnlyList<PickingQueueItemDto>>> GetQueueAsync(
        CancellationToken cancellationToken, int top = 200) =>
        Ok(await _picking.GetQueueAsync(top, cancellationToken));

    /// <summary>Danh sách phẳng các dòng vật tư (mode: Pending hoặc Issued) cho màn Picking (PC).</summary>
    [HttpGet("desktop-lines")]
    [Authorize(Policy = Policies.Picking)]
    public async Task<ActionResult<IReadOnlyList<PickingDesktopLineDto>>> GetDesktopLinesAsync(
        CancellationToken cancellationToken, string mode = "Pending", int top = 500) =>
        Ok(await _picking.GetDesktopLinesAsync(mode, top, cancellationToken));

    /// <summary>Bảng picking của một yêu cầu.</summary>
    [HttpGet("{requestId:int}")]
    [Authorize(Policy = Policies.RequestRead)]
    public async Task<ActionResult<PickingBoardDto>> GetBoardAsync(
        int requestId, CancellationToken cancellationToken) =>
        Ok(await _picking.GetBoardAsync(requestId, cancellationToken));

    /// <summary>Nhật ký các lần quét lỗi (sai kho, sai vật tư, vi phạm FIFO, kiện không Available).</summary>
    [HttpGet("{requestId:int}/exceptions")]
    [Authorize(Policy = Policies.RequestRead)]
    public async Task<ActionResult<IReadOnlyList<PickingExceptionLogDto>>> GetExceptionsAsync(
        int requestId, CancellationToken cancellationToken) =>
        Ok(await _picking.GetExceptionsAsync(requestId, cancellationToken));

    /// <summary>Nhận yêu cầu về mình để lấy hàng (spec 7.2 bước 5).</summary>
    [HttpPost("claim")]
    [Authorize(Policy = Policies.Picking)]
    public async Task<ActionResult<PickingBoardDto>> ClaimAsync(
        ClaimRequest request, CancellationToken cancellationToken) =>
        Ok(await _picking.ClaimAsync(request.RequestNumber, cancellationToken));

    /// <summary>Người đang giữ tự thả phiên.</summary>
    [HttpPost("{requestId:int}/release")]
    [Authorize(Policy = Policies.Picking)]
    public async Task<ActionResult<PickingBoardDto>> ReleaseAsync(
        int requestId, ReleaseClaimRequest request, CancellationToken cancellationToken) =>
        Ok(await _picking.ReleaseAsync(requestId, request.Reason, force: false, cancellationToken));

    /// <summary>GPS hoặc Admin cưỡng chế thu hồi, bắt buộc có lý do (OQ-06).</summary>
    [HttpPost("{requestId:int}/force-release")]
    [Authorize(Policy = Policies.PickingForceRelease)]
    public async Task<ActionResult<PickingBoardDto>> ForceReleaseAsync(
        int requestId, ReleaseClaimRequest request, CancellationToken cancellationToken) =>
        Ok(await _picking.ReleaseAsync(requestId, request.Reason, force: true, cancellationToken));

    /// <summary>Quét một kiện (spec 7.2 bước 7).</summary>
    [HttpPost("{requestId:int}/scan-package")]
    [Authorize(Policy = Policies.Picking)]
    public async Task<ActionResult<PickingBoardDto>> ScanPackageAsync(
        int requestId, ScanPackageRequest request, CancellationToken cancellationToken) =>
        Ok(await _picking.ScanPackageAsync(requestId, request, cancellationToken));

    /// <summary>Quét mã vật tư: cộng một size (vật tư chia kiện) hoặc một đơn vị.</summary>
    [HttpPost("{requestId:int}/scan-part")]
    [Authorize(Policy = Policies.Picking)]
    public async Task<ActionResult<PickingBoardDto>> ScanPartAsync(
        int requestId, ScanPartRequest request, CancellationToken cancellationToken) =>
        Ok(await _picking.ScanPartAsync(requestId, request, cancellationToken));

    /// <summary>Nhập số lượng lẻ (spec 7.4).</summary>
    [HttpPost("{requestId:int}/loose-quantity")]
    [Authorize(Policy = Policies.Picking)]
    public async Task<ActionResult<PickingBoardDto>> AddLooseAsync(
        int requestId, LooseQuantityRequest request, CancellationToken cancellationToken) =>
        Ok(await _picking.AddLooseQuantityAsync(requestId, request, cancellationToken));

    /// <summary>Chọn / bỏ chọn lý do thiếu hàng cho một dòng (master Shortage Reasons).</summary>
    [HttpPost("{requestId:int}/lines/{detailId:int}/shortage-reason")]
    [Authorize(Policy = Policies.Picking)]
    public async Task<ActionResult<PickingBoardDto>> SetLineShortageReasonAsync(
        int requestId, int detailId, SetLineShortageReasonRequest request,
        CancellationToken cancellationToken) =>
        Ok(await _picking.SetLineShortageReasonAsync(requestId, detailId, request, cancellationToken));

    /// <summary>Màn tablet: gõ thẳng số thực đã lấy cho một dòng.</summary>
    [HttpPost("{requestId:int}/lines/{detailId:int}/actual-quantity")]
    [Authorize(Policy = Policies.Picking)]
    public async Task<ActionResult<PickingBoardDto>> SetLineActualQuantityAsync(
        int requestId, int detailId, SetLineActualQuantityRequest request,
        CancellationToken cancellationToken) =>
        Ok(await _picking.SetLineActualQuantityAsync(requestId, detailId, request, cancellationToken));

    /// <summary>Hủy một lần quét ghi nhầm (OQ-14).</summary>
    [HttpPost("{requestId:int}/scans/{scanId:int}/void")]
    [Authorize(Policy = Policies.Picking)]
    public async Task<ActionResult<PickingBoardDto>> VoidScanAsync(
        int requestId, int scanId, VoidScanRequest request, CancellationToken cancellationToken) =>
        Ok(await _picking.VoidScanAsync(requestId, scanId, request.Reason, cancellationToken));

    /// <summary>Hoàn tất xuất kho, hoặc đóng thiếu hàng kèm lý do (spec 7.2, OQ-12).</summary>
    [HttpPost("{requestId:int}/complete")]
    [Authorize(Policy = Policies.Picking)]
    public async Task<ActionResult<PickingBoardDto>> CompleteAsync(
        int requestId, CompleteIssueRequest request, CancellationToken cancellationToken) =>
        Ok(await _picking.CompleteAsync(requestId, request, cancellationToken));
}
