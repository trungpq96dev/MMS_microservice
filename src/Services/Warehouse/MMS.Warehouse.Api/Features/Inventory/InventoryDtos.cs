namespace MMS.Warehouse.Features.Inventory;

public sealed record InventoryBalanceDto(
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    decimal OnHandQuantity,
    decimal ReservedQuantity,
    decimal InTransitQuantity,
    decimal AvailableQuantity,
    decimal? MinStockLevel,
    bool IsBelowMinimum,
    int LotCount,
    DateTime? LastMovementAt);

public sealed record BinStockDto(
    string WarehouseCode,
    // BinCode null: lô chưa được chỉ định vị trí, hàng nằm đâu đó trong kho.
    string? BinCode,
    string? BinName,
    string MaterialCode,
    string MaterialName,
    string UomCode,
    decimal OnHandQuantity,
    decimal AvailableQuantity,
    int LotCount,
    int PackageCount,
    DateOnly? OldestReceiptDate);

public sealed record InventoryLotDto(
    int Id,
    string LotNumber,
    int MaterialId,
    string MaterialCode,
    string MaterialName,
    string WarehouseCode,
    string? BinCode,
    DateOnly ReceiptDate,
    decimal UnitCost,
    decimal ReceivedQuantity,
    decimal OnHandQuantity,
    decimal ReservedQuantity,
    decimal AvailableQuantity,
    string Status,
    // FifoRank: thứ tự FIFO, 1 là lô phải lấy trước.
    int FifoRank);

public sealed record InventoryLedgerDto(
    long Id,
    string TransactionType,
    string TransactionTypeLabel,
    string MaterialCode,
    string MaterialName,
    string WarehouseCode,
    string? LotNumber,
    decimal QuantityIn,
    decimal QuantityOut,
    decimal BalanceAfter,
    string ReferenceType,
    string? ReferenceNo,
    string? UserName,
    string? Note,
    DateTime CreatedAt);

/// <summary>Đối chiếu số dư với sổ cái và với tổng các lô (spec 10.3).</summary>
public sealed record InventoryReconciliationDto(
    string MaterialCode,
    string WarehouseCode,
    decimal BalanceOnHand,
    decimal LedgerOnHand,
    decimal LotOnHand,
    decimal PackageOnHand,
    int ExcessPackageLots,
    bool IsMatched);
