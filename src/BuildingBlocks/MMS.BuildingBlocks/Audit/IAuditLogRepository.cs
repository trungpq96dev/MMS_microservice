namespace MMS.BuildingBlocks;

public interface IAuditLogRepository
{
    Task InsertAsync(AuditLog log, CancellationToken cancellationToken = default);
}

/// <summary>
/// Audit ghi vào DB của chính service, cùng transaction với nghiệp vụ. Phase 4
/// sẽ gom về Reporting qua Outbox; bản ghi tại chỗ vẫn là bản gốc.
/// </summary>
public sealed class AuditLogRepository(IUnitOfWork uow) : IAuditLogRepository
{
    public Task InsertAsync(AuditLog log, CancellationToken cancellationToken = default) =>
        uow.ExecuteSpAsync("dbo.usp_AuditLogs_Insert", new
        {
            log.UserId, log.UserName, log.Action, log.EntityType, log.EntityId, log.OldValue, log.NewValue,
            log.DeviceId, log.IPAddress, log.Description, log.CorrelationId, log.CreatedAt
        }, cancellationToken);
}
