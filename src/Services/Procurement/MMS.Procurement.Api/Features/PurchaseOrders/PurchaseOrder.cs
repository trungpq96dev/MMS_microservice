namespace MMS.Procurement.Features.PurchaseOrders;

/// <summary>
/// Một đơn mua hàng (dbo.PurchaseOrders, spec 9.2).
///
/// Kho và bin đích nằm ở mức đơn: QR kiện chỉ mang mã kiện, nên backend phải tự
/// biết hàng về đâu thay vì tin dữ liệu trong QR (spec 6.1).
/// </summary>
public sealed class PurchaseOrder
{
    public int      Id { get; set; }
    public string   PONumber { get; set; } = string.Empty;

    public int?     SupplierId { get; set; }
    public string   SupplierName { get; set; } = string.Empty;
    public string?  SupplierCode { get; set; }
    public string?  SupplierEmail { get; set; }

    public int      WarehouseId { get; set; }
    public int?     BinId { get; set; }

    public DateOnly OrderDate { get; set; }
    public DateOnly? ExpectedDate { get; set; }

    public string   Status { get; set; } = string.Empty;
    public decimal  TotalAmount { get; set; }

    public string?  Notes { get; set; }
    public string?  CancelReason { get; set; }

    /// <summary>Lý do kho từ chối lần xin hủy gần nhất.</summary>
    public string?  CancelRejectedBecause { get; set; }

    public int      CreatedByUserId { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? SentAt { get; set; }
    public DateTime? CompletedAt { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public byte[]   RowVersion { get; set; } = [];

    // Lấy kèm khi đọc, không lưu ở bảng PurchaseOrders.
    public string?  WarehouseCode { get; set; }
    public string?  WarehouseName { get; set; }
    public string?  BinCode { get; set; }
    public string?  CreatedByUserName { get; set; }
    public string?  CreatedByFullName { get; set; }

    public List<PurchaseOrderDetail> Details { get; set; } = [];
}

/// <summary>Một dòng vật tư của đơn mua (dbo.PurchaseOrderDetails).</summary>
public sealed class PurchaseOrderDetail
{
    public int      Id { get; set; }
    public int      PurchaseOrderId { get; set; }
    public int      LineNumber { get; set; }

    public int      MaterialId { get; set; }

    public decimal  OrderedQuantity { get; set; }
    public decimal  ReceivedQuantity { get; set; }

    public decimal  UnitPrice { get; set; }
    public decimal  LineAmount { get; set; }

    /// <summary>
    /// Chốt tại thời điểm tạo đơn. Cấu hình vật tư đổi sau không được phép đổi
    /// số kiện của một đơn đã sinh QR.
    /// </summary>
    public bool     PackingRequired { get; set; }

    public decimal  MasterMaterialSize { get; set; }

    public string?  Note { get; set; }

    /// <summary>
    /// Lý do nhận thiếu đã chọn cho dòng này (master dbo.ShortageReasons).
    /// Có giá trị nghĩa là kho đã giải thích phần thiếu, cho phép đóng đơn mà
    /// không cần nhà cung cấp giao nốt.
    /// </summary>
    /// <summary>Số kiện của dòng này, theo tem đã in và báo cáo của kho.</summary>
    public int      PackageCount { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    // Lấy kèm.
    public string?  MaterialCode { get; set; }
    public string?  MaterialName { get; set; }
    public string?  UomCode { get; set; }

    public decimal RemainingQuantity => OrderedQuantity - ReceivedQuantity;
}

/// <summary>
/// Một lần quét khi nhận hàng (dbo.ReceivingScans).
///
