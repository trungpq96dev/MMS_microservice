using MMS.Contracts;

namespace MMS.BuildingBlocks;

/// <summary>Tên service, dùng làm nguồn của audit và tracing.</summary>
public sealed record ServiceInfo(string Name);

public interface IAuditLogRepository
{
    Task InsertAsync(AuditLog log, CancellationToken cancellationToken = default);
}

/// <summary>
/// Audit ghi vào DB của chính service, cùng transaction với nghiệp vụ, rồi gửi
/// một bản về Reporting qua Outbox để tra cứu một chỗ.
/// </summary>
public sealed class AuditLogRepository(IUnitOfWork uow, IOutbox outbox, ServiceInfo service) : IAuditLogRepository
{
    public Task InsertAsync(AuditLog log, CancellationToken cancellationToken = default) =>
        uow.ExecuteInTransactionAsync(async ct =>
        {
            var id = await uow.ExecuteScalarAsync<long>(
                """
                INSERT INTO dbo.AuditLogs
                    (UserId, UserName, Action, EntityType, EntityId, OldValue, NewValue,
                     DeviceId, IPAddress, Description, CorrelationId, CreatedAt)
                OUTPUT INSERTED.Id
                VALUES
                    (@UserId, @UserName, @Action, @EntityType, @EntityId, @OldValue, @NewValue,
                     @DeviceId, @IPAddress, @Description, @CorrelationId, @CreatedAt);
                """,
                new
                {
                    log.UserId, log.UserName, log.Action, log.EntityType, log.EntityId, log.OldValue, log.NewValue,
                    log.DeviceId, log.IPAddress, log.Description, log.CorrelationId, log.CreatedAt
                }, ct);

            await outbox.EnqueueAsync(new AuditRecorded(
                service.Name, id, log.UserId, log.UserName, log.Action, log.EntityType, log.EntityId,
                log.OldValue, log.NewValue, log.DeviceId, log.IPAddress, log.Description, log.CorrelationId, log.CreatedAt), ct);

            return 0;
        }, cancellationToken: cancellationToken);
}

/// <summary>Gửi các dòng audit có từ trước khi Reporting ra đời. Reporting tự lọc trùng.</summary>
public sealed class AuditSnapshot(IUnitOfWork uow, ServiceInfo service) : ISnapshotSource
{
    public string Name => "audit:v1";

    public Task PublishAsync(CancellationToken ct) =>
        uow.ExecuteAsync(
            """
            INSERT INTO dbo.OutboxMessages (MessageId, RoutingKey, Payload, OccurredAt)
            SELECT NEWID(), @RoutingKey,
                   (SELECT @Name AS service, a.Id AS sourceId, a.UserId AS userId, a.UserName AS userName, a.Action AS action,
                           a.EntityType AS entityType, a.EntityId AS entityId, a.OldValue AS oldValue, a.NewValue AS newValue,
                           a.DeviceId AS deviceId, a.IPAddress AS iPAddress, a.Description AS description,
                           a.CorrelationId AS correlationId, a.CreatedAt AS createdAt
                    FOR JSON PATH, INCLUDE_NULL_VALUES, WITHOUT_ARRAY_WRAPPER),
                   a.CreatedAt
            FROM dbo.AuditLogs a
            ORDER BY a.Id;
            """, new { AuditRecorded.RoutingKey, service.Name }, ct);
}
