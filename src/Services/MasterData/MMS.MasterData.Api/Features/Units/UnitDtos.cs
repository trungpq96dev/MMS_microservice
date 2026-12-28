namespace MMS.MasterData.Features.Units;

/// <summary>Đơn vị tính (Master UoM).</summary>
public sealed record UnitOfMeasureDto(
    int Id,
    string Code,
    string Name,
    byte DecimalPlaces,
    bool IsActive,
    int MaterialCount);

public sealed record CreateUnitOfMeasureRequest(
    string Code,
    string Name,
    byte DecimalPlaces);

public sealed record UpdateUnitOfMeasureRequest(
    string Name,
    byte DecimalPlaces,
    bool IsActive);
