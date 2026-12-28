namespace MMS.Identity.Messaging;

public sealed class DepartmentChangedHandler(IUnitOfWork uow) : IIntegrationEventHandler<DepartmentChanged>
{
    public Task HandleAsync(DepartmentChanged e, MessageContext context, CancellationToken ct) =>
        uow.ExecuteAsync(
            """
            MERGE dbo.DepartmentReplicas WITH (HOLDLOCK) AS t
            USING (SELECT @Id AS Id) AS s ON t.Id = s.Id
            WHEN MATCHED AND t.Version < @Version THEN
                UPDATE SET Code = @Code, Name = @Name, IsActive = @IsActive, Version = @Version
            WHEN NOT MATCHED THEN
                INSERT (Id, Code, Name, IsActive, Version) VALUES (@Id, @Code, @Name, @IsActive, @Version);
            """,
            new { e.Id, e.Code, e.Name, e.IsActive, Version = context.Sequence }, ct);
}
