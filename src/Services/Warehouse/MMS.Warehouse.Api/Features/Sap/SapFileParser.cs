using System.Text;
using ClosedXML.Excel;

namespace MMS.Warehouse.Features.Sap;

/// <summary>
/// Đọc file SAP: .xlsx qua ClosedXML, .csv và .txt bằng tách ký tự ngăn cách
/// (spec 12.1 bước 3).
///
/// Lớp này cố tình không biết gì về vật tư hay kho. Nó chỉ trả lời "file có
/// đúng hình dạng không, và mỗi dòng mang những chữ gì" — việc "mã này có thật
/// không, số này có hợp lệ không" thuộc về service, nơi có danh mục trong tay.
/// Trộn hai việc lại thì không test riêng được phần nào.
/// </summary>
public sealed class SapFileParser : ISapFileParser
{
    public SapParseResult Parse(Stream content, string fileFormat) => fileFormat switch
    {
        SapFileFormats.Xlsx => ParseExcel(content),
        SapFileFormats.Csv  => ParseDelimited(content, ','),
        SapFileFormats.Txt  => ParseDelimited(content, '\t'),
        _ => SapParseResult.Failure(
            WarehouseErrors.SapUnsupportedFormat,
            $"Unsupported format \"{fileFormat}\". Only .xlsx, .csv, and .txt files are accepted."),
    };

    // ------------------------------------------------------------------ Excel --

    private static SapParseResult ParseExcel(Stream content)
    {
        using var workbook = new XLWorkbook(content);

        var sheet = workbook.Worksheets.FirstOrDefault();

        if (sheet is null)
        {
            return SapParseResult.Failure(WarehouseErrors.SapEmptyFile, "Excel file contains no worksheets.");
        }

        var used = sheet.RangeUsed();

        if (used is null)
        {
            return SapParseResult.Failure(WarehouseErrors.SapEmptyFile, "The first worksheet contains no data.");
        }

        var rows = used.RowsUsed().ToList();

        if (rows.Count == 0)
        {
            return SapParseResult.Failure(WarehouseErrors.SapEmptyFile, "The first worksheet contains no data.");
        }

        var header = rows[0].Cells().Select(c => c.GetString().Trim()).ToList();
        var map    = MapHeader(header);

        if (map.Error is not null)
        {
            return map.Error;
        }

        if (rows.Count == 1)
        {
            return SapParseResult.Failure(
                WarehouseErrors.SapEmptyFile, "File contains only the header row and no data rows.");
        }

        var parsed = new List<SapRawRow>(rows.Count - 1);

        foreach (var row in rows.Skip(1))
        {
            var cells = row.Cells(1, header.Count).Select(c => c.GetString().Trim()).ToList();

            if (cells.All(string.IsNullOrWhiteSpace))
            {
                continue;   // Dòng trống giữa bảng: bỏ qua, không coi là lỗi.
            }

            // Số dòng lấy từ chính Excel, không phải thứ tự đếm được: người mở
            // file bằng Excel sẽ tìm đúng dòng mà thông báo lỗi nhắc tới.
            parsed.Add(ToRawRow(row.RowNumber(), cells, map.Index!, string.Join(" | ", cells)));
        }

        return parsed.Count == 0
            ? SapParseResult.Failure(WarehouseErrors.SapEmptyFile, "No data rows found.")
            : SapParseResult.Success(parsed);
    }

    // ------------------------------------------------------------ CSV và TXT --

    private static SapParseResult ParseDelimited(Stream content, char delimiter)
    {
        using var reader = new StreamReader(content, detectEncodingFromByteOrderMarks: true);

        var text = reader.ReadToEnd();

        if (string.IsNullOrWhiteSpace(text))
        {
            return SapParseResult.Failure(WarehouseErrors.SapEmptyFile, "File is empty.");
        }

        var lines = text
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .ToList();

        if (lines.Count == 0)
        {
            return SapParseResult.Failure(WarehouseErrors.SapEmptyFile, "File is empty.");
        }

        var header = SplitLine(lines[0], delimiter);
        var map    = MapHeader(header);

        if (map.Error is not null)
        {
            return map.Error;
        }

        if (lines.Count == 1)
        {
            return SapParseResult.Failure(
                WarehouseErrors.SapEmptyFile, "File contains only the header row and no data rows.");
        }

        var parsed = new List<SapRawRow>(lines.Count - 1);

        for (var i = 1; i < lines.Count; i++)
        {
            var cells = SplitLine(lines[i], delimiter);

            if (cells.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            // Số cột khác tiêu đề thì các ô bên phải đã lệch chỗ. Nói ra ở
            // chính dòng ấy, đừng để nó thành một dòng "thiếu số lượng" khó
            // hiểu ở bước sau.
            var structureError = cells.Count == header.Count
                ? null
                : $"row has {cells.Count} column(s) but the header has {header.Count}";

            parsed.Add(ToRawRow(i + 1, cells, map.Index!, lines[i], structureError));
        }

        return parsed.Count == 0
            ? SapParseResult.Failure(WarehouseErrors.SapEmptyFile, "No data rows found.")
            : SapParseResult.Success(parsed);
    }

    /// <summary>
    /// Tách một dòng CSV có xét ngoặc kép.
    ///
    /// <c>line.Split(delimiter)</c> cắt luôn dấu phẩy nằm trong ngoặc kép, nên
    /// <c>"1,500,000"</c> vỡ thành ba ô và mọi cột sau nó trôi sang phải — file
    /// do chính hệ thống xuất ra lại không nạp lại được. Trong ngoặc kép, hai
    /// dấu nháy liền nhau là một dấu nháy thật.
    /// </summary>
    private static List<string> SplitLine(string line, char delimiter)
    {
        var cells   = new List<string>();
        var cell    = new StringBuilder();
        var inQuote = false;

        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];

            if (inQuote)
            {
                if (c != '"')
                {
                    cell.Append(c);
                }
                else if (i + 1 < line.Length && line[i + 1] == '"')
                {
                    cell.Append('"');
                    i++;
                }
                else
                {
                    inQuote = false;
                }

                continue;
            }

            if (c == '"')
            {
                inQuote = true;
            }
            else if (c == delimiter)
            {
                cells.Add(cell.ToString().Trim());
                cell.Clear();
            }
            else
            {
                cell.Append(c);
            }
        }

        cells.Add(cell.ToString().Trim());

        return cells;
    }

    // ----------------------------------------------------------------- header --

    private sealed record HeaderMap(Dictionary<string, int>? Index, SapParseResult? Error);

    /// <summary>
    /// Khớp tên cột với mẫu. So không phân biệt hoa thường và bỏ khoảng trắng:
    /// file do người xuất từ SAP ra hay có "Material Code" hoặc "MATERIALCODE",
    /// và từ chối vì chuyện đó thì cứng nhắc vô ích.
    /// </summary>
    private static HeaderMap MapHeader(IReadOnlyList<string> header)
    {
        var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < header.Count; i++)
        {
            var name = Normalize(header[i]);

            var known = SapFileTemplate.Columns.FirstOrDefault(c =>
                string.Equals(Normalize(c), name, StringComparison.OrdinalIgnoreCase));

            if (known is not null && !index.ContainsKey(known))
            {
                index[known] = i;
            }
        }

        var missing = SapFileTemplate.RequiredColumns.Where(c => !index.ContainsKey(c)).ToList();

        if (missing.Count > 0)
        {
            return new HeaderMap(null, SapParseResult.Failure(
                WarehouseErrors.SapInvalidHeader,
                $"Header row is missing required column(s): {string.Join(", ", missing)}. "
                + $"Expected columns: {string.Join(", ", SapFileTemplate.Columns)}."));
        }

        return new HeaderMap(index, null);
    }

    private static string Normalize(string value) =>
        value.Replace(" ", string.Empty).Replace("_", string.Empty).Trim();

    private static SapRawRow ToRawRow(
        int rowNumber, IReadOnlyList<string> cells, Dictionary<string, int> index, string rawLine,
        string? structureError = null) =>
        new(rowNumber,
            At(cells, index, SapFileTemplate.MaterialCode),
            At(cells, index, SapFileTemplate.MaterialName),
            At(cells, index, SapFileTemplate.WarehouseCode),
            At(cells, index, SapFileTemplate.QuantityIn),
            At(cells, index, SapFileTemplate.QuantityOut),
            At(cells, index, SapFileTemplate.Amount),
            At(cells, index, SapFileTemplate.AveragePrice),
            rawLine.Length > 1000 ? rawLine[..1000] : rawLine,
            structureError);

    private static string? At(
        IReadOnlyList<string> cells, Dictionary<string, int> index, string column) =>
        index.TryGetValue(column, out var i) && i < cells.Count ? cells[i] : null;
}
