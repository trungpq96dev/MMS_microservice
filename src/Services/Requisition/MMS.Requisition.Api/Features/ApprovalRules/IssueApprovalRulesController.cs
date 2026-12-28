using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.Requisition.Features.ApprovalRules;

/// <summary>
/// Quản trị Ma trận phân quyền duyệt xuất kho (Outbound -&gt; Approval Matrix).
/// Quyết định User A -&gt; Sếp E, User B -&gt; Sếp F theo phòng ban/chức vụ và cung cấp Email/SĐT gửi thông báo.
/// </summary>
[Route("api/issue-approval-rules")]
public sealed class IssueApprovalRulesController : ApiControllerBase
{
    private readonly IssueApprovalRuleService _service;
    private readonly ICurrentUser             _currentUser;

    public IssueApprovalRulesController(IssueApprovalRuleService service, ICurrentUser currentUser)
    {
        _service     = service;
        _currentUser = currentUser;
    }

    /// <summary>Danh sách quy tắc, lọc theo từng cột của bảng (không có ô tìm kiếm gộp).</summary>
    [HttpGet]
    [Authorize(Policy = Policies.ApprovalMatrixRead)]
    [ProducesResponseType(typeof(IReadOnlyList<IssueApprovalRuleDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<IssueApprovalRuleDto>>> SearchAsync(
        [FromQuery] IssueApprovalRuleFilter filter,
        CancellationToken ct) =>
        Ok(await _service.SearchAsync(filter, ct));

    /// <summary>Xuất Excel đúng những dòng đang lọc.</summary>
    [HttpGet("export")]
    [Authorize(Policy = Policies.ApprovalMatrixRead)]
    public async Task<IActionResult> ExportAsync(
        [FromQuery] IssueApprovalRuleFilter filter,
        CancellationToken ct)
    {
        var file = await _service.ExportAsync(filter, ct);
        return File(file.Content, file.ContentType, file.FileName);
    }

    /// <summary>Tra cứu Sếp duyệt &amp; GPS phụ trách của user hiện tại (hoặc userId chỉ định).</summary>
    [HttpGet("resolve")]
    [Authorize(Policy = Policies.RequestRead)]
    [ProducesResponseType(typeof(ResolvedApproverDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ResolvedApproverDto>> ResolveAsync(
        [FromQuery] int? userId,
        CancellationToken ct)
    {
        var targetUserId = userId ?? _currentUser.UserId ?? 0;
        return Ok(await _service.ResolveForUserAsync(targetUserId, ct));
    }

    [HttpPost]
    [Authorize(Policy = "ApprovalMatrix.Create")]
    [ProducesResponseType(typeof(IssueApprovalRuleDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<IssueApprovalRuleDto>> CreateAsync(
        [FromBody] SaveIssueApprovalRuleRequest request,
        CancellationToken ct)
    {
        var created = await _service.CreateAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = Policies.ApprovalMatrixWrite)]
    [ProducesResponseType(typeof(IssueApprovalRuleDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<IssueApprovalRuleDto>> UpdateAsync(
        int id,
        [FromBody] SaveIssueApprovalRuleRequest request,
        CancellationToken ct) =>
        Ok(await _service.UpdateAsync(id, request, ct));

    [HttpDelete("{id:int}")]
    [Authorize(Policy = "ApprovalMatrix.Delete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteAsync(int id, CancellationToken ct)
    {
        await _service.DeleteAsync(id, ct);
        return NoContent();
    }
}
