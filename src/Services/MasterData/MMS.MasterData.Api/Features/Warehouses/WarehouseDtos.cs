namespace MMS.MasterData.Features.Warehouses;

/// <summary>Kho.</summary>
public sealed record WarehouseDto(
    int Id,
    string Code,
    string Name,
    string WarehouseType,
    string? Description,
    bool IsActive,
    string RowVersion);

public sealed record CreateWarehouseRequest(string Code, string Name, string WarehouseType, string? Description);

public sealed record UpdateWarehouseRequest(string Name, string WarehouseType, string? Description, bool IsActive, string RowVersion);

/// <summary>Vị trí trong kho.</summary>
public sealed record WarehouseBinDto(
    int Id,
    int WarehouseId,
    string? WarehouseCode,
    string Code,
    string? Name,
    bool IsActive,
    string? ZoneCode = null,
    string? RackCode = null,
    string? ShelfLevel = null,
    string BinPurpose = "Storage");

public sealed record CreateWarehouseBinRequest(
    string Code,
    string? Name,
    string? ZoneCode = null,
    string? RackCode = null,
    string? ShelfLevel = null,
    string? BinPurpose = null);
