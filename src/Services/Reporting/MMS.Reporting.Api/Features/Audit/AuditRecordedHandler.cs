namespace MMS.Reporting.Features.Audit;

public sealed class AuditRecordedHandler(IUnitOfWork uow) : IIntegrationEventHandler<AuditRecorded>
{
    public Task HandleAsync(AuditRecorded e, MessageContext context, CancellationToken ct) =>
        uow.ExecuteAsync(
            """
            INSERT INTO dbo.AuditLogs
                (SourceService, SourceId, UserId, UserName, Action, EntityType, EntityId, OldValue, NewValue,
                 DeviceId, IPAddress, Description, CorrelationId, CreatedAt)
            SELECT @Service, @SourceId, @UserId, @UserName, @Action, @EntityType, @EntityId, @OldValue, @NewValue,
                   @DeviceId, @IPAddress, @Description, @CorrelationId, @CreatedAt
            WHERE NOT EXISTS (SELECT 1 FROM dbo.AuditLogs WITH (UPDLOCK, HOLDLOCK)
                              WHERE SourceService = @Service AND SourceId = @SourceId);
            """,
            new
            {
                e.Service, e.SourceId, e.UserId, e.UserName, e.Action, e.EntityType, e.EntityId, e.OldValue, e.NewValue,
                e.DeviceId, e.IPAddress, e.Description, e.CorrelationId, e.CreatedAt
            }, ct);
}
