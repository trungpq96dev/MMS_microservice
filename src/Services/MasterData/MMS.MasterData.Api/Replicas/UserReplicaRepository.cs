namespace MMS.MasterData.Replicas;

/// <summary>Bản sao người dùng. Nguồn sự thật nằm ở Identity.</summary>
public interface IUserReplicaRepository
{
    Task<bool> ExistsAsync(int id, CancellationToken ct = default);
}

public sealed class UserReplicaRepository(IUnitOfWork uow) : IUserReplicaRepository
{
    public async Task<bool> ExistsAsync(int id, CancellationToken ct = default) =>
        await uow.ExecuteScalarAsync<int>("SELECT COUNT(1) FROM dbo.UserReplicas WHERE Id = @id;", new { id }, ct) > 0;
}
