namespace MMS.Warehouse.Features.Receiving;

/// <summary>Một lần nhận hàng của một đơn (dbo.GoodsReceipts, spec 9.3).</summary>
public sealed class GoodsReceipt
{
    public int      Id { get; set; }
    public string   ReceiptNumber { get; set; } = string.Empty;

    public int      PurchaseOrderId { get; set; }
    public int      WarehouseId { get; set; }
    public int?     BinId { get; set; }

    public int      ReceivedByUserId { get; set; }
    public DateTime ReceivedAt { get; set; }
    public DateOnly ReceiptDate { get; set; }

    public decimal  TotalQuantity { get; set; }
    public decimal  TotalAmount { get; set; }

    public string?  Notes { get; set; }
    public string?  DeviceId { get; set; }

    public DateTime CreatedAt { get; set; }

    // Lấy kèm.
    public string?  PONumber { get; set; }
    public string?  ReceivedByUserName { get; set; }
    public string?  ReceivedByFullName { get; set; }

    public List<GoodsReceiptDetail> Details { get; set; } = [];
}

/// <summary>Số thực nhận theo từng dòng đơn (dbo.GoodsReceiptDetails).</summary>
public sealed class GoodsReceiptDetail
{
    public int      Id { get; set; }
    public int      GoodsReceiptId { get; set; }
    public int      PurchaseOrderDetailId { get; set; }

    public int      MaterialId { get; set; }
    public int      LotId { get; set; }

    public decimal  Quantity { get; set; }
    public decimal  UnitCost { get; set; }
    public decimal  LineAmount { get; set; }

    public DateTime CreatedAt { get; set; }

    // Lấy kèm.
    public string?  MaterialCode { get; set; }
    public string?  MaterialName { get; set; }
    public string?  LotNumber { get; set; }
}
