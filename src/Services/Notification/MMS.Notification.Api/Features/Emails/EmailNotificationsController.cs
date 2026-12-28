using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.Notification.Features.Emails;

/// <summary>
/// Hàng đợi email thông báo (spec 14). Chỉ để theo dõi và gửi lại; không có
/// endpoint nào tự soạn email, vì email luôn sinh ra từ một sự kiện nghiệp vụ.
/// </summary>
[Route("api/email-notifications")]
public sealed class EmailNotificationsController : ApiControllerBase
{
    private readonly EmailNotificationService _emails;

    public EmailNotificationsController(EmailNotificationService emails) => _emails = emails;

    /// <summary>Danh sách email đã xếp hàng, lọc theo trạng thái và sự kiện.</summary>
    [HttpGet]
    [Authorize(Policy = Policies.EmailRead)]
    [ProducesResponseType(typeof(PagedResult<EmailNotificationDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<EmailNotificationDto>>> SearchAsync(
        [FromQuery] PagedQuery query,
        [FromQuery] EmailNotificationFilter filter,
        CancellationToken cancellationToken) =>
        Ok(await _emails.SearchAsync(query, filter, cancellationToken));

    /// <summary>Đếm email theo trạng thái, cho dải tổng quan.</summary>
    [HttpGet("summary")]
    [Authorize(Policy = Policies.EmailRead)]
    [ProducesResponseType(typeof(IReadOnlyList<EmailStatusCountDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<EmailStatusCountDto>>> GetSummaryAsync(
        CancellationToken cancellationToken) =>
        Ok(await _emails.GetStatusSummaryAsync(cancellationToken));

    /// <summary>Chi tiết một email, kèm nội dung HTML đã dựng.</summary>
    [HttpGet("{id:int}")]
    [Authorize(Policy = Policies.EmailRead)]
    [ProducesResponseType(typeof(EmailNotificationDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EmailNotificationDetailDto>> GetAsync(
        int id, CancellationToken cancellationToken) =>
        Ok(await _emails.GetByIdAsync(id, cancellationToken));

    /// <summary>
    /// Đưa một email hỏng trở lại hàng đợi. Email đã gửi thành công thì từ
    /// chối, không để người vận hành vô tình gửi trùng cho người nhận.
    /// </summary>
    [HttpPost("{id:int}/requeue")]
    [Authorize(Policy = Policies.EmailManage)]
    [ProducesResponseType(typeof(EmailNotificationDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<EmailNotificationDetailDto>> RequeueAsync(
        int id, CancellationToken cancellationToken) =>
        Ok(await _emails.RequeueAsync(id, cancellationToken));
}
