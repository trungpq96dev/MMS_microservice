namespace MMS.Warehousing;

/// <summary>Một lô hàng trong kho (dbo.InventoryLots, spec 7.5).</summary>
public sealed class InventoryLot
{
    public int      Id { get; set; }
    public string   LotNumber { get; set; } = string.Empty;
    public int      MaterialId { get; set; }
    public int      WarehouseId { get; set; }
    public int?     BinId { get; set; }

    /// <summary>Thứ tự FIFO xếp theo cột này, rồi mới tới Id.</summary>
    public DateOnly ReceiptDate { get; set; }
    public decimal  UnitCost { get; set; }

    public decimal  ReceivedQuantity { get; set; }
    public decimal  OnHandQuantity { get; set; }
    public decimal  ReservedQuantity { get; set; }
    public decimal  AvailableQuantity { get; set; }

    public string   Status { get; set; } = LotStatuses.Active;
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    // Chỉ để hiển thị, lấy kèm khi join.
    public string?  MaterialCode { get; set; }
    public string?  MaterialName { get; set; }
    public string?  WarehouseCode { get; set; }
    public string?  BinCode { get; set; }
}

/// <summary>Tổng tồn của một vật tư tại một kho (dbo.InventoryBalances).</summary>
public sealed class InventoryBalance
{
    public int      Id { get; set; }
    public int      MaterialId { get; set; }
    public int      WarehouseId { get; set; }

    public decimal  OnHandQuantity { get; set; }
    public decimal  ReservedQuantity { get; set; }
    public decimal  InTransitQuantity { get; set; }
    public decimal  AvailableQuantity { get; set; }

    public DateTime? LastMovementAt { get; set; }

    public string?  MaterialCode { get; set; }
    public string?  MaterialName { get; set; }
    public string?  UomCode { get; set; }
    public string?  WarehouseCode { get; set; }
    public string?  WarehouseName { get; set; }
    public decimal? MinStockLevel { get; set; }
    public int      LotCount { get; set; }
}

/// <summary>Một dòng sổ cái kho (dbo.InventoryLedger, spec 10.2). Chỉ thêm.</summary>
public sealed class InventoryLedgerEntry
{
    public long     Id { get; set; }
    public string   TransactionType { get; set; } = string.Empty;
    public int      MaterialId { get; set; }
    public int      WarehouseId { get; set; }
    public int?     BinId { get; set; }
    public int?     LotId { get; set; }

    public decimal  QuantityIn { get; set; }
    public decimal  QuantityOut { get; set; }
    public decimal  BalanceAfter { get; set; }
    public decimal? UnitCost { get; set; }

    public string   ReferenceType { get; set; } = string.Empty;
    public int?     ReferenceId { get; set; }
    public string?  ReferenceNo { get; set; }

    public int?     UserId { get; set; }
    public string?  UserName { get; set; }
    public string?  Note { get; set; }
    public DateTime CreatedAt { get; set; }

    public string?  MaterialCode { get; set; }
    public string?  MaterialName { get; set; }
    public string?  WarehouseCode { get; set; }
    public string?  LotNumber { get; set; }
}

/// <summary>Kiện hàng có mã QR (dbo.Packages, spec 6.2).</summary>
public sealed class Package
{
    public int      Id { get; set; }
    public string   PackageNumber { get; set; } = string.Empty;
    public int      MaterialId { get; set; }
    public int      WarehouseId { get; set; }
    public int?     BinId { get; set; }
    public int?     LotId { get; set; }
    public decimal  Quantity { get; set; }
    public string   Status { get; set; } = PackageStatuses.Available;

    public int?     PurchaseOrderId { get; set; }

    /// <summary>Phiếu chuyển đang mang kiện này đi, khi Status = InTransit.</summary>
    public int?     StockTransferId { get; set; }

    public DateTime? ReceivedAt { get; set; }
    public DateTime? IssuedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public byte[]?  RowVersion { get; set; }

    public string?  MaterialCode { get; set; }
    public string?  MaterialName { get; set; }
    public string?  WarehouseCode { get; set; }
    public string?  BinCode { get; set; }
    public string?  LotNumber { get; set; }
    public DateOnly? LotReceiptDate { get; set; }
}
