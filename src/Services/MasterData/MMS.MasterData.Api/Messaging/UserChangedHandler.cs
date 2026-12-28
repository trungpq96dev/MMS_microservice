namespace MMS.MasterData.Messaging;

public sealed class UserChangedHandler(IUnitOfWork uow, ICacheService cache) : IIntegrationEventHandler<UserChanged>
{
    public async Task HandleAsync(UserChanged e, MessageContext context, CancellationToken ct)
    {
        await uow.ExecuteAsync(
            """
            MERGE dbo.UserReplicas WITH (HOLDLOCK) AS t
            USING (SELECT @Id AS Id) AS s ON t.Id = s.Id
            WHEN MATCHED AND t.Version < @Version THEN
                UPDATE SET UserName = @UserName, FullName = @FullName, IsActive = @IsActive, Version = @Version
            WHEN NOT MATCHED THEN
                INSERT (Id, UserName, FullName, IsActive, Version)
                VALUES (@Id, @UserName, @FullName, @IsActive, @Version);
            """,
            new { e.Id, e.UserName, e.FullName, e.IsActive, Version = context.Sequence }, ct);

        // Phòng ban đang cache kèm tên trưởng phòng.
        var managed = (await uow.QueryAsync<int>(
            "SELECT Id FROM dbo.Departments WHERE ManagerUserId = @Id;", new { e.Id }, ct)).ToList();

        context.OnCommitted(() => cache.RemoveManyAsync(managed.Select(CacheKeys.Department)));
    }
}
