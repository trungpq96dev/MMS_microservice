using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.Reporting.Features.Dashboard;

/// <summary>Màn hình tổng quan (spec 15.1).</summary>
[Route("api/dashboard")]
[Authorize]
public sealed class DashboardController : ApiControllerBase
{
    private readonly DashboardService _dashboard;

    public DashboardController(DashboardService dashboard) => _dashboard = dashboard;

    /// <summary>
    /// Toàn bộ số liệu tổng quan trong một lần gọi: KPI kèm xu hướng, ngân sách theo
    /// phòng ban, vật tư dưới tồn tối thiểu, nhập/xuất sáu tháng, việc chờ duyệt,
    /// hoạt động gần đây và thông báo hệ thống.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(DashboardDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<DashboardDto>> GetAsync(
        [FromQuery] int days = 7, CancellationToken cancellationToken = default) =>
        Ok(await _dashboard.GetAsync(days, cancellationToken));
}
