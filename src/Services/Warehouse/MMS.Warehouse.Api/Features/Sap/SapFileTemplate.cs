namespace MMS.Warehouse.Features.Sap;

/// <summary>
/// Mẫu file SAP mà demo nhận (spec 12.3 "validate file type và header").
///
/// Tên cột cố định và kiểm tra nghiêm. Nghe cứng nhắc, nhưng file đối chiếu kế
/// toán mà đọc nhầm cột thì số liệu vẫn ra, chỉ là sai — và không ai nhìn ra
/// cho tới lúc đóng kỳ. Thà từ chối ngay ở dòng tiêu đề.
/// </summary>
public static class SapFileTemplate
{
    public const string MaterialCode  = "MaterialCode";
    public const string MaterialName  = "MaterialName";
    public const string WarehouseCode = "WarehouseCode";
    public const string QuantityIn    = "QuantityIn";
    public const string QuantityOut   = "QuantityOut";
    public const string Amount        = "Amount";
    public const string AveragePrice  = "AveragePrice";

    /// <summary>Thứ tự cột trong mẫu; cũng là thứ tự khi xuất file.</summary>
    public static readonly string[] Columns =
    [
        MaterialCode, MaterialName, WarehouseCode, QuantityIn, QuantityOut, Amount, AveragePrice
    ];

    /// <summary>
    /// Cột bắt buộc phải có mặt. MaterialName và WarehouseCode không nằm trong
    /// đây: tên chỉ để người đọc nhìn, còn kho thì file tổng hợp của SAP có khi
    /// gộp toàn công ty — số liệu vẫn đối chiếu được theo vật tư.
    /// </summary>
    public static readonly string[] RequiredColumns =
    [
        MaterialCode, QuantityIn, QuantityOut, Amount
    ];
}
