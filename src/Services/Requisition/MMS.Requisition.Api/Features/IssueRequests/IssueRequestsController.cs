using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.Requisition.Features.IssueRequests;

/// <summary>Yêu cầu xuất kho và phê duyệt (spec 5).</summary>
[Route("api/issue-requests")]
public sealed class IssueRequestsController : ApiControllerBase
{
    private readonly IssueRequestService _requests;
    private readonly BudgetService       _budgets;

    public IssueRequestsController(IssueRequestService requests, BudgetService budgets)
    {
        _requests = requests;
        _budgets  = budgets;
    }

    /// <summary>
    /// Danh sách yêu cầu xuất. pendingForLevel = Leader hoặc GPS để lấy đúng
    /// hàng chờ duyệt của từng cấp.
    /// </summary>
    [HttpGet]
    [Authorize(Policy = Policies.RequestRead)]
    [ProducesResponseType(typeof(PagedResult<IssueRequestListItemDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<IssueRequestListItemDto>>> SearchAsync(
        [FromQuery] PagedQuery query,
        [FromQuery] IssueRequestFilter filter,
        CancellationToken cancellationToken) =>
        Ok(await _requests.SearchAsync(query, filter, cancellationToken));

    /// <summary>Chi tiết yêu cầu kèm dòng vật tư và lịch sử phê duyệt.</summary>
    [HttpGet("{id:int}")]
    [Authorize(Policy = Policies.RequestRead)]
    [ProducesResponseType(typeof(IssueRequestDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IssueRequestDetailDto>> GetAsync(
        int id, CancellationToken cancellationToken) =>
        Ok(await _requests.GetByIdAsync(id, cancellationToken));

    /// <summary>
    /// Xem trước ngân sách cho một yêu cầu: còn bao nhiêu, cần bao nhiêu, thiếu
    /// bao nhiêu. Chỉ để hiển thị, quyết định thật chốt lại lúc Leader duyệt.
    /// </summary>
    [HttpGet("{id:int}/budget-preview")]
    [Authorize(Policy = Policies.RequestRead)]
    [ProducesResponseType(typeof(BudgetPreviewDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<BudgetPreviewDto>> BudgetPreviewAsync(
        int id, CancellationToken cancellationToken)
    {
        var request = await _requests.GetByIdAsync(id, cancellationToken);

        return Ok(await _budgets.PreviewAsync(
            request.DepartmentId, request.BudgetPeriodId, request.BudgetAmount, cancellationToken));
    }

    /// <summary>Tạo yêu cầu mới, luôn ở trạng thái nháp.</summary>
    [HttpPost]
    [Authorize(Policy = Policies.RequestCreate)]
    [ProducesResponseType(typeof(IssueRequestDetailDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<IssueRequestDetailDto>> CreateAsync(
        [FromBody] CreateIssueRequestRequest request, CancellationToken cancellationToken)
    {
        var created = await _requests.CreateAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetAsync), new { id = created.Id }, created);
    }

    /// <summary>Sửa bản nháp; cần rowVersion của lần đọc gần nhất.</summary>
    [HttpPut("{id:int}")]
    [Authorize(Policy = Policies.RequestCreate)]
    [ProducesResponseType(typeof(IssueRequestDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<IssueRequestDetailDto>> UpdateAsync(
        int id, [FromBody] UpdateIssueRequestRequest request, CancellationToken cancellationToken) =>
        Ok(await _requests.UpdateAsync(id, request, cancellationToken));

    /// <summary>Submit để chuyển sang hàng chờ Leader duyệt.</summary>
    [HttpPost("{id:int}/submit")]
    [Authorize(Policy = Policies.RequestCreate)]
    [ProducesResponseType(typeof(IssueRequestDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<IssueRequestDetailDto>> SubmitAsync(
        int id, CancellationToken cancellationToken) =>
        Ok(await _requests.SubmitAsync(id, cancellationToken));

    /// <summary>Leader duyệt: kiểm tra và giữ chỗ ngân sách (spec 4.3).</summary>
    [HttpPost("{id:int}/leader-approve")]
    [Authorize(Policy = Policies.ApproveLeader)]
    [ProducesResponseType(typeof(IssueRequestDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<IssueRequestDetailDto>> LeaderApproveAsync(
        int id, [FromBody] ApprovalDecisionRequest decision, CancellationToken cancellationToken) =>
        Ok(await _requests.ApproveByLeaderAsync(id, decision, cancellationToken));

    /// <summary>Leader từ chối: không trừ ngân sách, bắt buộc có lý do.</summary>
    [HttpPost("{id:int}/leader-reject")]
    [Authorize(Policy = Policies.ApproveLeader)]
    [ProducesResponseType(typeof(IssueRequestDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<IssueRequestDetailDto>> LeaderRejectAsync(
        int id, [FromBody] ApprovalDecisionRequest decision, CancellationToken cancellationToken) =>
        Ok(await _requests.RejectByLeaderAsync(id, decision, cancellationToken));

    /// <summary>GPS duyệt: không trừ ngân sách lần hai (spec 4.4).</summary>
    [HttpPost("{id:int}/gps-approve")]
    [Authorize(Policy = Policies.ApproveGps)]
    [ProducesResponseType(typeof(IssueRequestDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<IssueRequestDetailDto>> GpsApproveAsync(
        int id, [FromBody] ApprovalDecisionRequest decision, CancellationToken cancellationToken) =>
        Ok(await _requests.ApproveByGpsAsync(id, decision, cancellationToken));

    /// <summary>GPS từ chối: hoàn toàn bộ khoản đã giữ chỗ, đúng một lần.</summary>
    [HttpPost("{id:int}/gps-reject")]
    [Authorize(Policy = Policies.ApproveGps)]
    [ProducesResponseType(typeof(IssueRequestDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<IssueRequestDetailDto>> GpsRejectAsync(
        int id, [FromBody] ApprovalDecisionRequest decision, CancellationToken cancellationToken) =>
        Ok(await _requests.RejectByGpsAsync(id, decision, cancellationToken));

    /// <summary>Hủy yêu cầu khi chưa qua GPS; hoàn ngân sách nếu đã giữ chỗ (OQ-02).</summary>
    [HttpPost("{id:int}/cancel")]
    [Authorize(Policy = Policies.RequestRead)]
    [ProducesResponseType(typeof(IssueRequestDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<IssueRequestDetailDto>> CancelAsync(
        int id, [FromBody] CancelIssueRequestRequest request, CancellationToken cancellationToken) =>
        Ok(await _requests.CancelAsync(id, request, cancellationToken));

    /// <summary>Xóa hẳn phiếu yêu cầu xuất kho khi còn ở trạng thái Draft.</summary>
    [HttpDelete("{id:int}")]
    [Authorize(Policy = Policies.RequestRead)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> DeleteDraftAsync(int id, CancellationToken cancellationToken)
    {
        await _requests.DeleteDraftAsync(id, cancellationToken);
        return NoContent();
    }
}
