namespace MMS.Reporting.Features.Audit;

/// <summary>Đọc audit log cho màn hình Audit (spec 15.1). Chỉ đọc, không ghi.</summary>
public sealed class AuditQueryService
{
    private readonly IAuditSearchRepository _auditLogs;

    public AuditQueryService(IAuditSearchRepository auditLogs) => _auditLogs = auditLogs;

    public async Task<PagedResult<AuditLogDto>> SearchAsync(
        PagedQuery query,
        AuditLogFilter filter,
        CancellationToken cancellationToken = default)
    {
        var page = await _auditLogs.SearchAsync(
            query, filter.EntityType, filter.EntityId, filter.Action,
            filter.UserId, filter.FromUtc, filter.ToUtc, cancellationToken);

        return new PagedResult<AuditLogDto>(
            page.Items.Select(ToDto).ToList(), page.Page, page.PageSize, page.TotalCount);
    }

    private static AuditLogDto ToDto(AuditLog a) => new(
        a.Id, a.UserId, a.UserName, a.Action, a.EntityType, a.EntityId,
        a.OldValue, a.NewValue, a.DeviceId, a.IPAddress, a.Description,
        a.CorrelationId, a.CreatedAt);
}
