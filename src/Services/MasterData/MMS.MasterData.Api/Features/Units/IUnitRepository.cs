namespace MMS.MasterData.Features.Units;

public interface IUnitRepository
{

    // --- UnitsOfMeasure ---
    Task<IReadOnlyList<UnitOfMeasure>> ListAllUnitsAsync(CancellationToken cancellationToken = default);
    Task<UnitOfMeasure?> GetUnitByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<UnitOfMeasure?> GetUnitByCodeAsync(string code, CancellationToken cancellationToken = default);
    Task<int> InsertUnitAsync(UnitOfMeasure uom, CancellationToken cancellationToken = default);
    Task<int> UpdateUnitAsync(int id, string name, byte decimalPlaces, bool isActive, CancellationToken cancellationToken = default);
}
