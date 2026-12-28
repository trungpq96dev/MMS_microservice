namespace MMS.Warehouse.Features.Stocktakes;

public sealed record StocktakeSessionDto(
    int Id,
    string SessionNumber,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    string? ZoneCode,
    string CountType,
    string Status,
    bool FreezeInventory,
    DateTime SnapshotAt,
    string? Notes,
    string CreatedByFullName,
    string? ApprovedByFullName,
    DateTime? ApprovedAt,
    DateTime CreatedAt,
    int TotalLines,
    int CountedLines,
    int VarianceLines);

public sealed record StocktakeLineDto(
    int Id,
    int SessionId,
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    int? LotId,
    string? LotNumber,
    int? BinId,
    string? BinCode,
    decimal SystemQty,
    decimal? CountedQty,
    decimal? VarianceQty,
    string? AdjustmentReason,
    string? CountedByFullName,
    DateTime? CountedAt);

public sealed record StocktakeDetailDto(
    StocktakeSessionDto Header,
    IReadOnlyList<StocktakeLineDto> Lines);

public sealed record CreateStocktakeRequest(
    int WarehouseId,
    string? ZoneCode = null,
    string CountType = "CycleCount",
    bool FreezeInventory = false,
    string? Notes = null);

public sealed record RecordStocktakeCountRequest(
    decimal CountedQty,
    string? AdjustmentReason = null,
    Guid? ScanId = null);
