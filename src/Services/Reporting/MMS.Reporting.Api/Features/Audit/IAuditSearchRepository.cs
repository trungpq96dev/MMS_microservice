namespace MMS.Reporting.Features.Audit;

public interface IAuditSearchRepository
{
    Task<PagedResult<AuditLog>> SearchAsync(
        PagedQuery query,
        string? entityType,
        string? entityId,
        string? action,
        int? userId,
        DateTime? fromUtc,
        DateTime? toUtc,
        CancellationToken cancellationToken = default);
}
