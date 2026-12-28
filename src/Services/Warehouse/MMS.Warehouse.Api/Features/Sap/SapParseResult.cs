namespace MMS.Warehouse.Features.Sap;

/// <summary>Một dòng đã tách khỏi file, chưa đối chiếu với danh mục.</summary>
/// <param name="RowNumber">Số dòng trong file, tính cả dòng tiêu đề.</param>
/// <param name="StructureError">
/// Dòng có số cột khác tiêu đề. Khi ấy các ô bên phải đã lệch chỗ, nên mọi giá
/// trị đọc ra đều đáng ngờ — báo luôn ở bước kiểm thay vì để chúng âm thầm
/// thành null hay rơi nhầm cột.
/// </param>
public sealed record SapRawRow(
    int RowNumber,
    string? MaterialCode,
    string? MaterialName,
    string? WarehouseCode,
    string? QuantityIn,
    string? QuantityOut,
    string? Amount,
    string? AveragePrice,
    string RawLine,
    string? StructureError = null);

/// <summary>Kết quả đọc file: hoặc hỏng ở mức file, hoặc ra một danh sách dòng.</summary>
public sealed class SapParseResult
{
    private SapParseResult() { }

    public bool IsValid { get; private init; }

    /// <summary>Mã lỗi khi hỏng ở mức file (sai đuôi, sai header, rỗng).</summary>
    public string? ErrorCode { get; private init; }

    public string? ErrorMessage { get; private init; }

    public IReadOnlyList<SapRawRow> Rows { get; private init; } = [];

    public static SapParseResult Success(IReadOnlyList<SapRawRow> rows) =>
        new() { IsValid = true, Rows = rows };

    public static SapParseResult Failure(string code, string message) =>
        new() { IsValid = false, ErrorCode = code, ErrorMessage = message };
}

/// <summary>Đọc file SAP thành các dòng thô. Cài ở tầng hạ tầng vì phụ thuộc ClosedXML.</summary>
public interface ISapFileParser
{
    SapParseResult Parse(Stream content, string fileFormat);
}
