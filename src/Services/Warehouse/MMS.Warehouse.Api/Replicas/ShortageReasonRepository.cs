namespace MMS.Warehouse.Replicas;

/// <summary>Lý do thiếu, đọc từ bản sao của MasterData.</summary>
public interface IShortageReasonRepository
{
    Task<ShortageReason?> GetShortageReasonByIdAsync(int id, CancellationToken ct = default);
}

public sealed class ShortageReasonRepository(IUnitOfWork uow) : IShortageReasonRepository
{
    public Task<ShortageReason?> GetShortageReasonByIdAsync(int id, CancellationToken ct = default) =>
        uow.QueryFirstOrDefaultAsync<ShortageReason>(
            "SELECT Id, Code, NameEn, NameVi, Scope, SortOrder, IsActive FROM dbo.ShortageReasonReplicas WHERE Id = @id;",
            new { id }, ct);
}
