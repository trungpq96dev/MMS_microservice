namespace MMS.Identity.Replicas;

/// <summary>Bản sao phòng ban. Nguồn sự thật nằm ở MasterData.</summary>
public sealed record DepartmentReplica(int Id, string Code, string Name, bool IsActive);

public interface IDepartmentReplicaRepository
{
    Task<DepartmentReplica?> GetByIdAsync(int id, CancellationToken ct = default);
}

public sealed class DepartmentReplicaRepository(IUnitOfWork uow) : IDepartmentReplicaRepository
{
    public Task<DepartmentReplica?> GetByIdAsync(int id, CancellationToken ct = default) =>
        uow.QueryFirstOrDefaultAsync<DepartmentReplica>(
            "SELECT Id, Code, Name, IsActive FROM dbo.DepartmentReplicas WHERE Id = @id;", new { id }, ct);
}
