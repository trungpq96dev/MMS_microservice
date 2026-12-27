using System.Globalization;
using ClosedXML.Excel;

namespace MMS.BuildingBlocks;

public sealed class ClosedXmlMasterExcelCodec : IMasterExcelCodec
{
    public byte[] WriteWorkbook(
        string dataSheetName,
        IReadOnlyList<string> headers,
        IReadOnlyList<IReadOnlyList<object?>> rows,
        IReadOnlyList<MasterExcelColumnGuide>? guides = null)
    {
        using var wb = new XLWorkbook();
        var safeName = string.IsNullOrWhiteSpace(dataSheetName)
            ? "Data"
            : dataSheetName.Length > 31 ? dataSheetName[..31] : dataSheetName;

        var ws = wb.Worksheets.Add(safeName);

        // Hàng 1: Header chính xác theo schema Import (giữ nguyên tên cột để import lại trực tiếp).
        for (var col = 0; col < headers.Count; col++)
        {
            var cell = ws.Cell(1, col + 1);
            cell.Value = headers[col];
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1E3A8A");
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cell.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
        }
        ws.Row(1).Height = 24;

        // Hàng 2..N: Dữ liệu.
        for (var r = 0; r < rows.Count; r++)
        {
            var rowValues = rows[r];
            for (var c = 0; c < headers.Count && c < rowValues.Count; c++)
            {
                var cell = ws.Cell(r + 2, c + 1);
                var val = rowValues[c];
                switch (val)
                {
                    case null:
                        cell.Value = Blank.Value;
                        break;
                    case bool b:
                        cell.Value = b ? 1 : 0;
                        break;
                    case int i:
                        cell.Value = i;
                        break;
                    case long l:
                        cell.Value = l;
                        break;
                    case decimal d:
                        cell.Value = d;
                        break;
                    case double dbl:
                        cell.Value = dbl;
                        break;
                    case DateTime dt:
                        cell.Value = dt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                        break;
                    default:
                        cell.Value = val.ToString();
                        break;
                }
            }
        }

        ws.SheetView.FreezeRows(1);
        if (headers.Count > 0)
        {
            ws.Range(1, 1, Math.Max(1, rows.Count + 1), headers.Count).SetAutoFilter();
        }
        ws.Columns().AdjustToContents(10, 48);

        // Sheet 2: Hướng dẫn cột (không ảnh hưởng khi Import vì Import chỉ đọc Sheet 1).
        if (guides is { Count: > 0 })
        {
            var help = wb.Worksheets.Add("Guide");
            string[] helpHeaders = ["Column Name (Sheet 1)", "Required", "Description & Rules", "Example"];
            for (var i = 0; i < helpHeaders.Length; i++)
            {
                var c = help.Cell(1, i + 1);
                c.Value = helpHeaders[i];
                c.Style.Font.Bold = true;
                c.Style.Fill.BackgroundColor = XLColor.FromHtml("#E0E7FF");
            }

            for (var i = 0; i < guides.Count; i++)
            {
                var g = guides[i];
                help.Cell(i + 2, 1).Value = g.ColumnName;
                help.Cell(i + 2, 2).Value = g.Required ? "Yes" : "No";
                help.Cell(i + 2, 3).Value = g.Description;
                help.Cell(i + 2, 4).Value = g.Example;
            }

            var noteRow = guides.Count + 3;
            help.Cell(noteRow, 1).Value = "IMPORTANT NOTE:";
            help.Cell(noteRow, 1).Style.Font.Bold = true;
            help.Cell(noteRow, 2).Value =
                "Keep the header row on Sheet 1 unchanged. When re-importing this file: existing codes are AUTOMATICALLY UPDATED, and new codes are AUTOMATICALLY INSERTED. Boolean columns accept: 1/0, true/false, Yes/No.";
            help.Columns().AdjustToContents(12, 65);
        }

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public IReadOnlyList<MasterExcelRow> ReadRows(Stream stream)
    {
        XLWorkbook wb;
        try
        {
            wb = new XLWorkbook(stream);
        }
        catch (Exception ex)
        {
            throw new BusinessRuleException(
                ErrorCodes.ValidationFailed,
                $"Unable to read Excel file (.xlsx): {ex.Message}");
        }

        using (wb)
        {
            var ws = wb.Worksheets.FirstOrDefault()
                     ?? throw new BusinessRuleException(ErrorCodes.ValidationFailed, "Excel file contains no data worksheets.");

            var range = ws.RangeUsed();
            if (range is null)
            {
                return [];
            }

            var firstRow = range.FirstRow().RowNumber();
            var lastRow  = range.LastRow().RowNumber();
            var firstCol = range.FirstColumn().ColumnNumber();
            var lastCol  = range.LastColumn().ColumnNumber();

            var headerMap = new List<(int Col, string Name)>();
            for (var col = firstCol; col <= lastCol; col++)
            {
                var raw = ws.Cell(firstRow, col).GetFormattedString()?.Trim();
                if (!string.IsNullOrWhiteSpace(raw))
                {
                    headerMap.Add((col, raw));
                }
            }

            if (headerMap.Count == 0)
            {
                throw new BusinessRuleException(ErrorCodes.ValidationFailed, "Header row (row 1) of the Excel file is empty.");
            }

            var result = new List<MasterExcelRow>();
            for (var r = firstRow + 1; r <= lastRow; r++)
            {
                var dict = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
                var hasAnyValue = false;

                foreach (var (col, name) in headerMap)
                {
                    var cell = ws.Cell(r, col);
                    string? text = cell.IsEmpty()
                        ? null
                        : cell.DataType switch
                        {
                            XLDataType.Number  => cell.GetDouble().ToString("G", CultureInfo.InvariantCulture),
                            XLDataType.Boolean => cell.GetBoolean() ? "1" : "0",
                            _                  => cell.GetFormattedString()?.Trim()
                        };

                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        hasAnyValue = true;
                    }

                    dict[name] = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
                }

                if (hasAnyValue)
                {
                    result.Add(new MasterExcelRow(r, dict));
                }
            }

            return result;
        }
    }
}
