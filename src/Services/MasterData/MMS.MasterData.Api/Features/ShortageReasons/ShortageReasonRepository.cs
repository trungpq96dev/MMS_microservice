namespace MMS.MasterData.Features.ShortageReasons;

public sealed class ShortageReasonRepository(
    IUnitOfWork uow)
    : IShortageReasonRepository
{
    private readonly IUnitOfWork _uow = uow;

    // -------------------------------------------------------- ShortageReasons

    public async Task<IReadOnlyList<ShortageReason>> ListAllShortageReasonsAsync(
        CancellationToken cancellationToken = default) =>
        (await _uow.QuerySpAsync<ShortageReason>(
            "dbo.usp_ShortageReasons_ListAll", cancellationToken: cancellationToken)).ToList();

    public async Task<IReadOnlyList<ShortageReason>> ListActiveShortageReasonsAsync(
        string? scope, CancellationToken cancellationToken = default) =>
        (await _uow.QuerySpAsync<ShortageReason>(
            "dbo.usp_ShortageReasons_ListActive", new { Scope = scope }, cancellationToken)).ToList();

    public Task<ShortageReason?> GetShortageReasonByIdAsync(int id, CancellationToken cancellationToken = default) =>
        _uow.QueryFirstOrDefaultSpAsync<ShortageReason>(
            "dbo.usp_ShortageReasons_GetById", new { Id = id }, cancellationToken);

    public async Task<string> NextShortageReasonCodeAsync(CancellationToken cancellationToken = default) =>
        await _uow.ExecuteScalarSpAsync<string>(
            "dbo.usp_ShortageReasons_NextCode", cancellationToken: cancellationToken) ?? "SR-01";

    public Task<int> InsertShortageReasonAsync(ShortageReason reason, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_ShortageReasons_Insert",
            new { reason.Code, reason.NameEn, reason.NameVi, reason.Scope, reason.SortOrder, reason.IsActive },
            cancellationToken);

    public Task<int> UpdateShortageReasonAsync(
        int id, string nameEn, string nameVi, string scope, int sortOrder, bool isActive,
        CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_ShortageReasons_Update",
            new { Id = id, NameEn = nameEn, NameVi = nameVi, Scope = scope, SortOrder = sortOrder, IsActive = isActive },
            cancellationToken);
}
