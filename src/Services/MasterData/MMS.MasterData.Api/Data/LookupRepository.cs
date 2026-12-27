namespace MMS.MasterData;

public sealed class LookupRepository : ILookupRepository
{
    private readonly IUnitOfWork _uow;

    public LookupRepository(IUnitOfWork uow) => _uow = uow;

    public async Task<IReadOnlyList<MaterialCategory>> GetCategoriesAsync(CancellationToken cancellationToken = default) =>
        (await _uow.QuerySpAsync<MaterialCategory>(
            "dbo.usp_Lookups_GetCategories", cancellationToken: cancellationToken)).ToList();

    public async Task<IReadOnlyList<UnitOfMeasure>> GetUnitsOfMeasureAsync(CancellationToken cancellationToken = default) =>
        (await _uow.QuerySpAsync<UnitOfMeasure>(
            "dbo.usp_Lookups_GetUnitsOfMeasure", cancellationToken: cancellationToken)).ToList();

    public async Task<IReadOnlyList<Supplier>> GetSuppliersAsync(CancellationToken cancellationToken = default) =>
        (await _uow.QuerySpAsync<Supplier>(
            "dbo.usp_Lookups_GetSuppliers", cancellationToken: cancellationToken)).ToList();

    public Task<string?> GetSystemConfigValueAsync(string key, CancellationToken cancellationToken = default) =>
        _uow.QueryFirstOrDefaultSpAsync<string?>(
            "dbo.usp_Lookups_GetSystemConfigValue", new { Key = key }, cancellationToken);

    public async Task<IReadOnlyDictionary<string, string>> GetSystemConfigAsync(CancellationToken cancellationToken = default)
    {
        var rows = await _uow.QuerySpAsync<SystemConfigEntry>(
            "dbo.usp_Lookups_GetSystemConfig", cancellationToken: cancellationToken);

        return rows.ToDictionary(x => x.ConfigKey, x => x.ConfigValue, StringComparer.OrdinalIgnoreCase);
    }
}
