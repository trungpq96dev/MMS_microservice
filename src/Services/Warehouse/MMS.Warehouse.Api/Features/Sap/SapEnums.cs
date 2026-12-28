namespace MMS.Warehouse.Features.Sap;

/// <summary>Trạng thái một kỳ kế toán (spec 12.1 bước 9).</summary>
public static class FiscalPeriodStatuses
{
    public const string Open   = "Open";
    public const string Closed = "Closed";

    public static string Label(string status) => status switch
    {
        Open   => "Open",
        Closed => "Closed",
        _      => status,
    };
}

/// <summary>Định dạng file SAP được nhận (spec 12.1 bước 3).</summary>
public static class SapFileFormats
{
    public const string Xlsx = "Xlsx";
    public const string Csv  = "Csv";
    public const string Txt  = "Txt";

    /// <summary>Đuôi file -> định dạng; null nghĩa là không nhận.</summary>
    public static string? FromExtension(string? extension) =>
        extension?.ToLowerInvariant() switch
        {
            ".xlsx" => Xlsx,
            ".csv"  => Csv,
            ".txt"  => Txt,
            _       => null,
        };
}

/// <summary>Số phận một lô nạp file.</summary>
public static class SapImportStatuses
{
    /// <summary>Không dòng nào dùng được; lô này coi như chưa nạp.</summary>
    public const string Rejected = "Rejected";

    /// <summary>Đã nạp, chờ chạy đối chiếu.</summary>
    public const string Validated = "Validated";

    /// <summary>Đã chạy đối chiếu ít nhất một lượt.</summary>
    public const string Reconciled = "Reconciled";

    public static string Label(string status) => status switch
    {
        Rejected   => "Rejected",
        Validated  => "Validated",
        Reconciled => "Reconciled",
        _          => status,
    };
}

/// <summary>Sáu kết luận có thể có cho một vật tư sau khi đối chiếu (spec 12.2).</summary>
public static class ReconciliationResultTypes
{
    public const string Matched          = "Matched";
    public const string QuantityMismatch = "QuantityMismatch";
    public const string PriceDifference  = "PriceDifference";
    public const string BudgetDifference = "BudgetDifference";
    public const string MissingInSap     = "MissingInSap";
    public const string MissingInMms     = "MissingInMms";

    public static readonly string[] All =
    [
        Matched, QuantityMismatch, PriceDifference, BudgetDifference, MissingInSap, MissingInMms
    ];

    public static string Label(string type) => type switch
    {
        Matched          => "Matched",
        QuantityMismatch => "Quantity Mismatch",
        PriceDifference  => "Average Price Difference",
        BudgetDifference => "Budget Exceeded",
        MissingInSap     => "In MMS Only (Missing in SAP)",
        MissingInMms     => "In SAP Only (Missing in MMS)",
        _                => type,
    };

    /// <summary>
    /// Dòng khớp không cần ai xử. Năm loại còn lại đều phải có điều chỉnh hoặc
    /// nằm trong ngưỡng mới cho đóng kỳ (OQ-09).
    /// </summary>
    public static bool NeedsAttention(string type) => type != Matched;
}

/// <summary>Kiểu điều chỉnh của kế toán (spec 12.1 bước 7).</summary>
public static class AdjustmentTypes
{
    /// <summary>Cấp thêm ngân sách cho phòng ban; sinh bút toán ngân sách thật.</summary>
    public const string BudgetTopUp = "BudgetTopUp";

    /// <summary>Ghi nhận chênh lệch giá, không đụng tới ngân sách.</summary>
    public const string PriceCorrection = "PriceCorrection";

    /// <summary>Giải trình lệch số lượng bằng lời, chờ kiểm kê xử lý.</summary>
    public const string QuantityNote = "QuantityNote";

    public static readonly string[] All = [BudgetTopUp, PriceCorrection, QuantityNote];

    public static bool IsKnown(string type) => Array.IndexOf(All, type) >= 0;

    public static string Label(string type) => type switch
    {
        BudgetTopUp     => "Budget Top-Up",
        PriceCorrection => "Price Correction",
        QuantityNote    => "Quantity Explanation",
        _               => type,
    };
}
