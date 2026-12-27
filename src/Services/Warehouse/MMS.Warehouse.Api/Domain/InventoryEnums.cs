namespace MMS.Warehousing;

/// <summary>Loại giao dịch kho (spec 10.2).</summary>
public static class InventoryTransactionTypes
{
    public const string GoodsReceipt = "GoodsReceipt";
    public const string GoodsIssue   = "GoodsIssue";
    public const string TransferOut  = "TransferOut";
    public const string TransferIn   = "TransferIn";
    public const string Adjustment   = "Adjustment";
    public const string Reversal     = "Reversal";
}

/// <summary>Chứng từ sinh ra dòng sổ cái kho.</summary>
public static class InventoryReferenceTypes
{
    public const string Seed             = "Seed";
    public const string IssueTransaction = "IssueTransaction";
    public const string GoodsReceipt     = "GoodsReceipt";
    public const string Transfer         = "Transfer";
    public const string Adjustment       = "Adjustment";
}

/// <summary>Trạng thái lô hàng.</summary>
public static class LotStatuses
{
    public const string Active   = "Active";
    public const string Depleted = "Depleted";
    public const string Blocked  = "Blocked";
}

/// <summary>Trạng thái kiện hàng (OQ-05 thêm Damaged).</summary>
public static class PackageStatuses
{
    /// <summary>
    /// Đã sinh QR lúc tạo PO nhưng hàng chưa về (spec 9.1).
    ///
    /// Không để kiện chưa nhận mang trạng thái sẵn sàng: tồn kho sẽ có hàng
    /// chưa tồn tại, và đối chiếu sẽ báo thừa kiện.
    /// </summary>
    public const string Expected  = "Expected";

    public const string Available = "Available";
    public const string Issued    = "Issued";
    public const string InTransit = "InTransit";
    public const string Damaged   = "Damaged";

    /// <summary>Chỉ kiện còn nguyên và đang nằm trong kho mới quét xuất được.</summary>
    public static bool IsPickable(string status) => status == Available;

    public static string Label(string status) => status switch
    {
        Expected  => "Expected",
        Available => "Available",
        Issued    => "Issued",
        InTransit => "In Transit",
        Damaged   => "Damaged",
        _         => status,
    };
}
