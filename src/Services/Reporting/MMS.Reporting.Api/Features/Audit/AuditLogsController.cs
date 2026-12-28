using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.Reporting.Features.Audit;

/// <summary>Tra cứu audit log (spec 13, 18 - Audit).</summary>
[Route("api/audit-logs")]
[Authorize(Policy = Policies.AuditRead)]
public sealed class AuditLogsController : ApiControllerBase
{
    private readonly AuditQueryService _auditLogs;

    public AuditLogsController(AuditQueryService auditLogs) => _auditLogs = auditLogs;

    /// <summary>Danh sách audit log, lọc theo đối tượng, hành động, người dùng và khoảng thời gian.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<AuditLogDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<AuditLogDto>>> SearchAsync(
        [FromQuery] PagedQuery query,
        [FromQuery] AuditLogFilter filter,
        CancellationToken cancellationToken) =>
        Ok(await _auditLogs.SearchAsync(query, filter, cancellationToken));
}
