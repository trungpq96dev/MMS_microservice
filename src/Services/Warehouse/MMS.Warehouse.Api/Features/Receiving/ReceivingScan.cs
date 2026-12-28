namespace MMS.Warehouse.Features.Receiving;

/// <summary>
/// Một lần quét khi nhận hàng (dbo.ReceivingScans).
///
/// Quét xong vẫn chưa phải tồn kho: <see cref="GoodsReceiptId"/> chỉ được điền
/// khi lần quét này đã chốt vào một phiếu nhận (spec 9.3).
/// </summary>
public sealed class ReceivingScan
{
    public int      Id { get; set; }
    public int      PurchaseOrderId { get; set; }
    public int      PurchaseOrderDetailId { get; set; }

    public Guid     ScanId { get; set; }

    public string   ScanType { get; set; } = string.Empty;
    public int?     PackageId { get; set; }
    public int      MaterialId { get; set; }
    public decimal  Quantity { get; set; }

    public int?     GoodsReceiptId { get; set; }

    public int      ScannedByUserId { get; set; }
    public string?  DeviceId { get; set; }
    public DateTime? ClientScannedAt { get; set; }

    public DateTime? VoidedAt { get; set; }
    public int?     VoidedByUserId { get; set; }
    public string?  VoidReason { get; set; }

    public string?  Note { get; set; }
    public DateTime CreatedAt { get; set; }

    // Lấy kèm.
    public string?  PackageNumber { get; set; }
    public string?  MaterialCode { get; set; }
    public string?  ScannedByUserName { get; set; }
    public string?  ScannedByFullName { get; set; }

    public bool IsPosted => GoodsReceiptId is not null;
}
