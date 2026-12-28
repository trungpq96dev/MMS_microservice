namespace MMS.Warehouse.Features.Picking;

/// <summary>
/// Một phiên lấy hàng: một người giữ một yêu cầu để picking (dbo.PickingSessions).
/// Phiên chưa có ReleasedAt chính là claim đang hiệu lực (spec 7.3).
/// </summary>
public sealed class PickingSession
{
    public int      Id { get; set; }
    public int      IssueRequestId { get; set; }

    public int      ClaimedByUserId { get; set; }
    public DateTime ClaimedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? LastScanAt { get; set; }

    public DateTime? ReleasedAt { get; set; }
    public int?     ReleasedByUserId { get; set; }
    public string?  ReleaseType { get; set; }
    public string?  ReleaseReason { get; set; }

    public string?  DeviceId { get; set; }
    public DateTime CreatedAt { get; set; }

    public string?  ClaimedByUserName { get; set; }
    public string?  ClaimedByFullName { get; set; }
    public string?  RequestNumber { get; set; }

    public bool IsActive => ReleasedAt is null;
}

/// <summary>Một lần quét kiện hoặc nhập số lẻ (dbo.PickingScans).</summary>
public sealed class PickingScan
{
    public int      Id { get; set; }
    public int      PickingSessionId { get; set; }
    public int      IssueRequestId { get; set; }
    public int      IssueRequestDetailId { get; set; }

    /// <summary>Khóa chống trùng do tablet sinh (QĐ-04).</summary>
    public Guid     ScanId { get; set; }

    public string   ScanType { get; set; } = string.Empty;
    public int?     PackageId { get; set; }
    public int      MaterialId { get; set; }
    public int?     LotId { get; set; }
    public decimal  Quantity { get; set; }

    public int      ScannedByUserId { get; set; }
    public string?  DeviceId { get; set; }
    public DateTime? ClientScannedAt { get; set; }

    public DateTime? VoidedAt { get; set; }
    public int?     VoidedByUserId { get; set; }
    public string?  VoidReason { get; set; }

    public string?  Note { get; set; }
    public DateTime CreatedAt { get; set; }

    public string?  PackageNumber { get; set; }
    public string?  MaterialCode { get; set; }
    public string?  MaterialName { get; set; }
    public string?  LotNumber { get; set; }
    public string?  ScannedByFullName { get; set; }

    public bool IsVoided => VoidedAt is not null;
}

/// <summary>Phiếu xuất kho, sinh đúng một lần cho mỗi yêu cầu (dbo.IssueTransactions).</summary>
public sealed class IssueTransaction
{
    public int      Id { get; set; }
    public string   TransactionNumber { get; set; } = string.Empty;
    public int      IssueRequestId { get; set; }
    public int      WarehouseId { get; set; }

    public int      IssuedByUserId { get; set; }
    public DateTime TransactionDate { get; set; }

    public decimal  TotalQuantity { get; set; }
    public decimal  TotalAmount { get; set; }
    public bool     IsShortClosed { get; set; }
    public string?  ClosingReason { get; set; }

    public DateTime CreatedAt { get; set; }

    public string?  RequestNumber { get; set; }
    public string?  WarehouseCode { get; set; }
    public string?  IssuedByFullName { get; set; }

    public List<IssueTransactionLine> Lines { get; set; } = [];
}

/// <summary>Phân bổ theo lô của một phiếu xuất (dbo.IssueTransactionLines, spec 7.5).</summary>
public sealed class IssueTransactionLine
{
    public int      Id { get; set; }
    public int      IssueTransactionId { get; set; }
    public int      IssueRequestDetailId { get; set; }

    public int      MaterialId { get; set; }
    public int      WarehouseId { get; set; }
    public int      LotId { get; set; }
    public int?     BinId { get; set; }

    public decimal  Quantity { get; set; }
    public decimal  UnitCost { get; set; }
    public decimal  UnitPrice { get; set; }
    public decimal  Amount { get; set; }
    public DateTime CreatedAt { get; set; }

    public string?  MaterialCode { get; set; }
    public string?  MaterialName { get; set; }
    public string?  LotNumber { get; set; }
    public DateOnly? LotReceiptDate { get; set; }
}
