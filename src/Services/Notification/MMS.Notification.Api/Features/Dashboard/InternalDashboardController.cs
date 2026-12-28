using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.Notification.Features.Dashboard;

/// <summary>Phần số liệu của service này trên trang tổng quan; chỉ Reporting gọi.</summary>
[ApiController]
[Authorize]
[Route("internal/dashboard")]
public sealed class InternalDashboardController(IUnitOfWork uow) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<NotificationDashboardSlice>> GetAsync(CancellationToken cancellationToken) =>
        Ok(await uow.QueryFirstOrDefaultAsync<NotificationDashboardSlice>(
            """
            SELECT COUNT(1) AS FailedEmailsCount, MAX(ISNULL(UpdatedAt, CreatedAt)) AS LatestEmailIssueAt
            FROM dbo.EmailNotifications WHERE Status IN (N'Failed', N'Dead');
            """, null, cancellationToken));
}
