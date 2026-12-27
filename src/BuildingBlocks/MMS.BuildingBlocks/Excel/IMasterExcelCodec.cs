namespace MMS.BuildingBlocks;

/// <summary>Một dòng đọc từ Sheet 1 của file Excel Master (giữ số dòng thực để báo lỗi).</summary>
public sealed record MasterExcelRow(
    int RowNumber,
    IReadOnlyDictionary<string, string?> Values);

/// <summary>Mô tả cột ghi sang sheet HuongDan để người dùng biết định dạng nhập.</summary>
public sealed record MasterExcelColumnGuide(
    string ColumnName,
    string Description,
    bool Required,
    string Example);

/// <summary>
/// Mã hóa / giải mã file Excel (.xlsx) đồng nhất cho Import &amp; Export Master Data.
/// File Export có cấu trúc Sheet 1 giống hệt file Import để người dùng xuất ra,
/// chỉnh sửa / thêm dòng rồi nhập lại ngay mà không cần đổi cột.
/// </summary>
public interface IMasterExcelCodec
{
    byte[] WriteWorkbook(
        string dataSheetName,
        IReadOnlyList<string> headers,
        IReadOnlyList<IReadOnlyList<object?>> rows,
        IReadOnlyList<MasterExcelColumnGuide>? guides = null);

    IReadOnlyList<MasterExcelRow> ReadRows(Stream stream);
}
