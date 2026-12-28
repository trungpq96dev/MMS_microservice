namespace MMS.Warehouse.Features.Inventory;

public sealed record ExpiryAlertDto(
    int LotId,
    string LotNumber,
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    string PickingStrategy,
    int WarehouseId,
    string WarehouseCode,
    string? BinCode,
    DateOnly ReceiptDate,
    DateOnly ExpiryDate,
    int DaysRemaining,
    decimal OnHandQuantity,
    decimal AvailableQuantity,
    string AlertLevel);

public sealed record AgingStockDto(
    int LotId,
    string LotNumber,
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    int WarehouseId,
    string WarehouseCode,
    string? BinCode,
    DateOnly ReceiptDate,
    int AgeDays,
    string AgeBucket,
    decimal OnHandQuantity,
    decimal AvailableQuantity,
    decimal StockValue);

public sealed record SplitPackageRequest(decimal SplitQty, int? NewBinId = null);

public sealed record SplitPackageResultDto(
    int ChildPackageId,
    string ChildPackageNumber,
    decimal ChildQuantity,
    decimal RemainingParentQuantity);
