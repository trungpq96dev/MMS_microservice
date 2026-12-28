namespace MMS.Reporting.Features.Audit;

public sealed class AuditSearchRepository : IAuditSearchRepository
{
    private readonly IUnitOfWork _uow;

    public AuditSearchRepository(IUnitOfWork uow) => _uow = uow;

    public async Task<PagedResult<AuditLog>> SearchAsync(
        PagedQuery query,
        string? entityType,
        string? entityId,
        string? action,
        int? userId,
        DateTime? fromUtc,
        DateTime? toUtc,
        CancellationToken cancellationToken = default)
    {
        // Audit mặc định xem mới nhất trước.
        var sortDesc = string.IsNullOrWhiteSpace(query.SortBy) || query.SortDescending;

        var parameters = new
        {
            EntityType = entityType,
            EntityId   = entityId,
            Action     = action,
            UserId     = userId,
            FromUtc    = fromUtc,
            ToUtc      = toUtc,
            Search     = query.Search,
            SortBy     = query.SortBy,
            SortDesc   = sortDesc,
            Offset     = query.Offset,
            PageSize   = query.PageSize
        };

        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_AuditLogs_Search", parameters, cancellationToken);

        var total = await grid.ReadSingleAsync<int>();
        var items = (await grid.ReadAsync<AuditLog>()).ToList();

        return new PagedResult<AuditLog>(items, query.Page, query.PageSize, total);
    }
}
