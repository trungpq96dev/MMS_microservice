namespace MMS.MasterData.Features.Units;

public sealed class UnitRepository(
    IUnitOfWork uow)
    : IUnitRepository
{
    private readonly IUnitOfWork _uow = uow;

    // -------------------------------------------------------- UnitsOfMeasure

    public async Task<IReadOnlyList<UnitOfMeasure>> ListAllUnitsAsync(CancellationToken cancellationToken = default) =>
        (await _uow.QuerySpAsync<UnitOfMeasure>("dbo.usp_UnitsOfMeasure_ListAll", cancellationToken: cancellationToken)).ToList();

    public Task<UnitOfMeasure?> GetUnitByIdAsync(int id, CancellationToken cancellationToken = default) =>
        _uow.QueryFirstOrDefaultSpAsync<UnitOfMeasure>("dbo.usp_UnitsOfMeasure_GetById", new { Id = id }, cancellationToken);

    public Task<UnitOfMeasure?> GetUnitByCodeAsync(string code, CancellationToken cancellationToken = default) =>
        _uow.QueryFirstOrDefaultSpAsync<UnitOfMeasure>("dbo.usp_UnitsOfMeasure_GetByCode", new { Code = code }, cancellationToken);

    public Task<int> InsertUnitAsync(UnitOfMeasure uom, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_UnitsOfMeasure_Insert",
            new { uom.Code, uom.Name, uom.DecimalPlaces, uom.IsActive },
            cancellationToken);

    public Task<int> UpdateUnitAsync(
        int id, string name, byte decimalPlaces, bool isActive, CancellationToken cancellationToken = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_UnitsOfMeasure_Update",
            new { Id = id, Name = name, DecimalPlaces = decimalPlaces, IsActive = isActive },
            cancellationToken);
}
