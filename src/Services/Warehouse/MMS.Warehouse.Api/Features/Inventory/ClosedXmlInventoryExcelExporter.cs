using System.Globalization;
using ClosedXML.Excel;

namespace MMS.Warehouse.Features.Inventory;

public sealed class ClosedXmlInventoryExcelExporter : IInventoryExcelExporter
{
    private const string DailyNumFormat = "#,##0.##;-#,##0.##;\"-\"";
    private const string TotalNumFormat = "#,##0.##";

    private static readonly XLColor Navy = XLColor.FromHtml("#1E3A8A");
    private static readonly XLColor NavyDark = XLColor.FromHtml("#0F172A");
    private static readonly XLColor SlateText = XLColor.FromHtml("#334155");
    private static readonly XLColor MutedText = XLColor.FromHtml("#64748B");
    private static readonly XLColor MetaBg = XLColor.FromHtml("#EFF6FF");
    private static readonly XLColor HeaderBlueBg = XLColor.FromHtml("#DBEAFE");
    private static readonly XLColor HeaderSlateBg = XLColor.FromHtml("#E2E8F0");
    private static readonly XLColor WeekendBg = XLColor.FromHtml("#F1F5F9");
    private static readonly XLColor ZebraBg = XLColor.FromHtml("#F8FAFC");
    private static readonly XLColor TotalBg = XLColor.FromHtml("#E0E7FF");

    private static readonly XLColor InBg = XLColor.FromHtml("#DCFCE7");
    private static readonly XLColor InText = XLColor.FromHtml("#15803D");
    private static readonly XLColor OutBg = XLColor.FromHtml("#FFEDD5");
    private static readonly XLColor OutText = XLColor.FromHtml("#C2410C");
    private static readonly XLColor BadBg = XLColor.FromHtml("#FEF2F2");
    private static readonly XLColor BadText = XLColor.FromHtml("#DC2626");
    private static readonly XLColor BadCellBg = XLColor.FromHtml("#FEE2E2");

    private static readonly XLColor BorderGrid = XLColor.FromHtml("#CBD5E1");
    private static readonly XLColor BorderInner = XLColor.FromHtml("#E2E8F0");
    private static readonly XLColor BorderDivider = XLColor.FromHtml("#64748B");

    public byte[] ExportDailyReconciliation(
        InventoryDailyReconciliationDto data,
        string? warehouseLabel,
        string? materialFilter,
        int tzOffsetMinutes)
    {
        var tzOffset = Math.Clamp(tzOffsetMinutes, -720, 840);
        var localNow = DateTime.UtcNow.AddMinutes(tzOffset);
        var localToday = DateOnly.FromDateTime(localNow);
        var checkMismatch = data.ToDate >= localToday;

        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Inventory Reconciliation");
        ws.Style.Font.FontName = "Calibri";
        ws.Style.Font.FontSize = 10;

        // Column map:
        // 1: Part Code | 2: Material Name | 3: UoM | 4: Warehouse | 5: Opening
        // 6 .. 5 + 2*days.Count: (IN, OUT) per day
        // totalInCol, totalOutCol, closingCol, statusCol
        const int fixedLeftCols = 5;
        var dayCount = data.Dates.Count;
        var firstDayCol = fixedLeftCols + 1;
        var lastDayCol = fixedLeftCols + dayCount * 2;
        var totalInCol = lastDayCol + 1;
        var totalOutCol = lastDayCol + 2;
        var closingCol = lastDayCol + 3;
        var statusCol = lastDayCol + 4;
        var lastCol = statusCol;

        // ---- Row 1: Title Banner ----
        var titleRange = ws.Range(1, 1, 1, lastCol);
        titleRange.Merge();
        var titleCell = ws.Cell(1, 1);
        titleCell.Value = "INVENTORY DAILY RECONCILIATION REPORT";
        titleCell.Style.Font.Bold = true;
        titleCell.Style.Font.FontSize = 15;
        titleCell.Style.Font.FontColor = XLColor.White;
        titleCell.Style.Fill.BackgroundColor = Navy;
        titleCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        titleCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        titleCell.Style.Alignment.Indent = 1;
        ws.Row(1).Height = 32;

        // ---- Row 2: Metadata / Filters Strip ----
        var metaRange = ws.Range(2, 1, 2, lastCol);
        metaRange.Merge();
        var whText = string.IsNullOrWhiteSpace(warehouseLabel) ? "All Warehouses" : warehouseLabel.Trim();
        var matText = string.IsNullOrWhiteSpace(materialFilter) ? "All" : materialFilter.Trim();
        var mismatchCount = checkMismatch
            ? data.Rows.Count(r => Math.Abs(r.ClosingStock - r.CurrentStock) > 0.0001m)
            : 0;
        var statusSummary = checkMismatch
            ? (mismatchCount > 0 ? $"{mismatchCount} mismatch(es)" : "All matched")
            : "Historical period";

        var metaCell = ws.Cell(2, 1);
        metaCell.Value =
            $"Period: {data.FromDate:dd/MM/yyyy} – {data.ToDate:dd/MM/yyyy}   |   " +
            $"Warehouse: {whText}   |   Part Filter: {matText}   |   " +
            $"Items: {data.Rows.Count}   |   Days: {dayCount}   |   " +
            $"Status: {statusSummary}   |   Exported: {localNow:dd/MM/yyyy HH:mm}";
        metaCell.Style.Font.Italic = true;
        metaCell.Style.Font.FontSize = 9.5;
        metaCell.Style.Font.FontColor = SlateText;
        metaCell.Style.Fill.BackgroundColor = MetaBg;
        metaCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        metaCell.Style.Alignment.Indent = 1;
        metaRange.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
        metaRange.Style.Border.BottomBorderColor = Navy;
        ws.Row(2).Height = 20;

        ws.Row(3).Height = 8;

        // ---- Rows 4 & 5: 2-tier Header ----
        const int headTop = 4;
        const int headSub = 5;
        ws.Row(headTop).Height = 22;
        ws.Row(headSub).Height = 18;

        string[] leftHeaders = ["Part Code", "Material Name", "UoM", "Warehouse", "Opening"];
        for (var i = 0; i < leftHeaders.Length; i++)
        {
            var col = i + 1;
            var r = ws.Range(headTop, col, headSub, col);
            r.Merge();
            var c = ws.Cell(headTop, col);
            c.Value = leftHeaders[i];
            c.Style.Font.Bold = true;
            c.Style.Font.FontColor = XLColor.White;
            c.Style.Fill.BackgroundColor = Navy;
            c.Style.Alignment.Horizontal = col == 5
                ? XLAlignmentHorizontalValues.Right
                : (col == 3 ? XLAlignmentHorizontalValues.Center : XLAlignmentHorizontalValues.Left);
            c.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            r.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            r.Style.Border.OutsideBorderColor = XLColor.FromHtml("#3B5998");
        }

        // Day headers (2 sub-columns per day: IN / OUT)
        for (var i = 0; i < dayCount; i++)
        {
            var date = data.Dates[i];
            var inCol = firstDayCol + i * 2;
            var outCol = inCol + 1;
            var isWeekend = date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
            var isToday = date == localToday;

            var groupRange = ws.Range(headTop, inCol, headTop, outCol);
            groupRange.Merge();
            var groupCell = ws.Cell(headTop, inCol);
            groupCell.Value = date.ToString("dd/MM", CultureInfo.InvariantCulture);
            groupCell.Style.Font.Bold = true;
            groupCell.Style.Font.FontSize = 9.5;
            groupCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            groupCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

            if (isToday)
            {
                groupCell.Style.Fill.BackgroundColor = XLColor.FromHtml("#2563EB");
                groupCell.Style.Font.FontColor = XLColor.White;
            }
            else if (isWeekend)
            {
                groupCell.Style.Fill.BackgroundColor = HeaderSlateBg;
                groupCell.Style.Font.FontColor = SlateText;
            }
            else
            {
                groupCell.Style.Fill.BackgroundColor = HeaderBlueBg;
                groupCell.Style.Font.FontColor = Navy;
            }

            groupRange.Style.Border.TopBorder = XLBorderStyleValues.Medium;
            groupRange.Style.Border.TopBorderColor = Navy;
            groupRange.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
            groupRange.Style.Border.BottomBorderColor = BorderDivider;
            groupRange.Style.Border.LeftBorder = XLBorderStyleValues.Thin;
            groupRange.Style.Border.LeftBorderColor = BorderDivider;
            groupRange.Style.Border.RightBorder = XLBorderStyleValues.Thin;
            groupRange.Style.Border.RightBorderColor = BorderDivider;

            var inHead = ws.Cell(headSub, inCol);
            inHead.Value = "IN";
            inHead.Style.Font.Bold = true;
            inHead.Style.Font.FontSize = 8.5;
            inHead.Style.Font.FontColor = InText;
            inHead.Style.Fill.BackgroundColor = InBg;
            inHead.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            inHead.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            inHead.Style.Border.LeftBorder = XLBorderStyleValues.Thin;
            inHead.Style.Border.LeftBorderColor = BorderDivider;
            inHead.Style.Border.RightBorder = XLBorderStyleValues.Hair;
            inHead.Style.Border.RightBorderColor = BorderGrid;
            inHead.Style.Border.BottomBorder = XLBorderStyleValues.Medium;
            inHead.Style.Border.BottomBorderColor = Navy;

            var outHead = ws.Cell(headSub, outCol);
            outHead.Value = "OUT";
            outHead.Style.Font.Bold = true;
            outHead.Style.Font.FontSize = 8.5;
            outHead.Style.Font.FontColor = OutText;
            outHead.Style.Fill.BackgroundColor = OutBg;
            outHead.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            outHead.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            outHead.Style.Border.RightBorder = XLBorderStyleValues.Thin;
            outHead.Style.Border.RightBorderColor = BorderDivider;
            outHead.Style.Border.BottomBorder = XLBorderStyleValues.Medium;
            outHead.Style.Border.BottomBorderColor = Navy;
        }

        // Right summary headers
        StyleRightHeader(ws, headTop, headSub, totalInCol, "Total In", InText);
        StyleRightHeader(ws, headTop, headSub, totalOutCol, "Total Out", OutText);
        StyleRightHeader(ws, headTop, headSub, closingCol, "Closing", Navy);
        StyleRightHeader(ws, headTop, headSub, statusCol, "Status", SlateText);

        // Thick dividers framing left Opening and right Total In
        ws.Range(headTop, fixedLeftCols, headSub, fixedLeftCols).Style.Border.RightBorder = XLBorderStyleValues.Medium;
        ws.Range(headTop, fixedLeftCols, headSub, fixedLeftCols).Style.Border.RightBorderColor = Navy;
        ws.Range(headTop, totalInCol, headSub, totalInCol).Style.Border.LeftBorder = XLBorderStyleValues.Medium;
        ws.Range(headTop, totalInCol, headSub, totalInCol).Style.Border.LeftBorderColor = Navy;

        // ---- Data Rows ----
        const int firstDataRow = 6;
        var rowCount = data.Rows.Count;
        var lastDayColLetter = dayCount > 0 ? XLHelper.GetColumnLetterFromNumber(lastDayCol) : null;
        var firstDayColLetter = dayCount > 0 ? XLHelper.GetColumnLetterFromNumber(firstDayCol) : null;
        var totalInLetter = XLHelper.GetColumnLetterFromNumber(totalInCol);
        var totalOutLetter = XLHelper.GetColumnLetterFromNumber(totalOutCol);

        for (var rIdx = 0; rIdx < rowCount; rIdx++)
        {
            var r = firstDataRow + rIdx;
            var item = data.Rows[rIdx];
            var isMismatched = checkMismatch && Math.Abs(item.ClosingStock - item.CurrentStock) > 0.0001m;
            var rowBg = isMismatched ? BadBg : (rIdx % 2 == 1 ? ZebraBg : XLColor.White);

            ws.Row(r).Height = 20;

            var codeCell = ws.Cell(r, 1);
            codeCell.Value = item.MaterialCode;
            codeCell.Style.Font.Bold = true;
            codeCell.Style.Font.FontName = "Consolas";
            codeCell.Style.Font.FontSize = 9.5;
            codeCell.Style.Font.FontColor = NavyDark;

            var nameCell = ws.Cell(r, 2);
            nameCell.Value = item.MaterialName;
            nameCell.Style.Font.FontColor = SlateText;

            var uomCell = ws.Cell(r, 3);
            uomCell.Value = item.UomCode;
            uomCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            uomCell.Style.Font.FontColor = MutedText;

            var whCell = ws.Cell(r, 4);
            whCell.Value = item.WarehouseCode;
            whCell.Style.Font.FontName = "Consolas";
            whCell.Style.Font.FontSize = 9.5;
            whCell.Style.Font.FontColor = SlateText;
            whCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            var openCell = ws.Cell(r, 5);
            openCell.Value = item.OpeningStock;
            openCell.Style.NumberFormat.Format = TotalNumFormat;
            openCell.Style.Font.Bold = true;
            openCell.Style.Font.FontColor = SlateText;
            openCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

            // Apply base fill & horizontal border to fixed left cells
            for (var c = 1; c <= fixedLeftCols; c++)
            {
                var cell = ws.Cell(r, c);
                cell.Style.Fill.BackgroundColor = rowBg;
                cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                cell.Style.Border.TopBorder = XLBorderStyleValues.Thin;
                cell.Style.Border.TopBorderColor = BorderGrid;
                cell.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
                cell.Style.Border.BottomBorderColor = BorderGrid;
                cell.Style.Border.LeftBorder = XLBorderStyleValues.Thin;
                cell.Style.Border.LeftBorderColor = BorderGrid;
                cell.Style.Border.RightBorder = c == fixedLeftCols
                    ? XLBorderStyleValues.Medium
                    : XLBorderStyleValues.Thin;
                cell.Style.Border.RightBorderColor = c == fixedLeftCols ? Navy : BorderGrid;
            }

            // Daily IN / OUT cells
            for (var dIdx = 0; dIdx < dayCount; dIdx++)
            {
                var dayData = dIdx < item.Days.Count ? item.Days[dIdx] : null;
                var inQty = dayData?.InQuantity ?? 0m;
                var outQty = dayData?.OutQuantity ?? 0m;
                var isWeekend = data.Dates[dIdx].DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
                var baseDayBg = isMismatched ? BadBg : (isWeekend ? WeekendBg : rowBg);

                var inCol = firstDayCol + dIdx * 2;
                var outCol = inCol + 1;

                var inCell = ws.Cell(r, inCol);
                inCell.Value = inQty;
                inCell.Style.NumberFormat.Format = DailyNumFormat;
                inCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                inCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                inCell.Style.Fill.BackgroundColor = inQty > 0 ? InBg : baseDayBg;
                inCell.Style.Font.Bold = inQty > 0;
                inCell.Style.Font.FontColor = inQty > 0 ? InText : XLColor.FromHtml("#CBD5E1");
                inCell.Style.Border.TopBorder = XLBorderStyleValues.Thin;
                inCell.Style.Border.TopBorderColor = BorderGrid;
                inCell.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
                inCell.Style.Border.BottomBorderColor = BorderGrid;
                inCell.Style.Border.LeftBorder = XLBorderStyleValues.Thin;
                inCell.Style.Border.LeftBorderColor = BorderDivider;
                inCell.Style.Border.RightBorder = XLBorderStyleValues.Hair;
                inCell.Style.Border.RightBorderColor = BorderInner;

                var outCell = ws.Cell(r, outCol);
                outCell.Value = outQty;
                outCell.Style.NumberFormat.Format = DailyNumFormat;
                outCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                outCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                outCell.Style.Fill.BackgroundColor = outQty > 0 ? OutBg : baseDayBg;
                outCell.Style.Font.Bold = outQty > 0;
                outCell.Style.Font.FontColor = outQty > 0 ? OutText : XLColor.FromHtml("#CBD5E1");
                outCell.Style.Border.TopBorder = XLBorderStyleValues.Thin;
                outCell.Style.Border.TopBorderColor = BorderGrid;
                outCell.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
                outCell.Style.Border.BottomBorderColor = BorderGrid;
                outCell.Style.Border.RightBorder = XLBorderStyleValues.Thin;
                outCell.Style.Border.RightBorderColor = BorderDivider;
            }

            // Right summary columns with live Excel formulas
            var totalInCell = ws.Cell(r, totalInCol);
            if (dayCount > 0)
            {
                totalInCell.FormulaA1 = $"SUMIF(${firstDayColLetter}${headSub}:${lastDayColLetter}${headSub},\"IN\",{firstDayColLetter}{r}:{lastDayColLetter}{r})";
            }
            else
            {
                totalInCell.Value = 0m;
            }
            totalInCell.Style.NumberFormat.Format = TotalNumFormat;
            totalInCell.Style.Font.Bold = item.TotalIn > 0;
            totalInCell.Style.Font.FontColor = item.TotalIn > 0 ? InText : MutedText;
            totalInCell.Style.Fill.BackgroundColor = rowBg;
            totalInCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            totalInCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            totalInCell.Style.Border.LeftBorder = XLBorderStyleValues.Medium;
            totalInCell.Style.Border.LeftBorderColor = Navy;
            totalInCell.Style.Border.RightBorder = XLBorderStyleValues.Thin;
            totalInCell.Style.Border.RightBorderColor = BorderGrid;
            totalInCell.Style.Border.TopBorder = XLBorderStyleValues.Thin;
            totalInCell.Style.Border.TopBorderColor = BorderGrid;
            totalInCell.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
            totalInCell.Style.Border.BottomBorderColor = BorderGrid;

            var totalOutCell = ws.Cell(r, totalOutCol);
            if (dayCount > 0)
            {
                totalOutCell.FormulaA1 = $"SUMIF(${firstDayColLetter}${headSub}:${lastDayColLetter}${headSub},\"OUT\",{firstDayColLetter}{r}:{lastDayColLetter}{r})";
            }
            else
            {
                totalOutCell.Value = 0m;
            }
            totalOutCell.Style.NumberFormat.Format = TotalNumFormat;
            totalOutCell.Style.Font.Bold = item.TotalOut > 0;
            totalOutCell.Style.Font.FontColor = item.TotalOut > 0 ? OutText : MutedText;
            totalOutCell.Style.Fill.BackgroundColor = rowBg;
            totalOutCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            totalOutCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            totalOutCell.Style.Border.RightBorder = XLBorderStyleValues.Thin;
            totalOutCell.Style.Border.RightBorderColor = BorderGrid;
            totalOutCell.Style.Border.TopBorder = XLBorderStyleValues.Thin;
            totalOutCell.Style.Border.TopBorderColor = BorderGrid;
            totalOutCell.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
            totalOutCell.Style.Border.BottomBorderColor = BorderGrid;

            var closeCell = ws.Cell(r, closingCol);
            closeCell.FormulaA1 = $"E{r}+{totalInLetter}{r}-{totalOutLetter}{r}";
            closeCell.Style.NumberFormat.Format = TotalNumFormat;
            closeCell.Style.Font.Bold = true;
            closeCell.Style.Font.FontColor = isMismatched ? BadText : NavyDark;
            closeCell.Style.Fill.BackgroundColor = isMismatched ? BadCellBg : rowBg;
            closeCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            closeCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            closeCell.Style.Border.RightBorder = XLBorderStyleValues.Thin;
            closeCell.Style.Border.RightBorderColor = BorderGrid;
            closeCell.Style.Border.TopBorder = XLBorderStyleValues.Thin;
            closeCell.Style.Border.TopBorderColor = BorderGrid;
            closeCell.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
            closeCell.Style.Border.BottomBorderColor = BorderGrid;

            var stCell = ws.Cell(r, statusCol);
            stCell.Value = !checkMismatch
                ? "Historical"
                : (isMismatched ? $"Mismatch (Cur: {item.CurrentStock:#,##0.##})" : "Matched");
            stCell.Style.Font.Bold = isMismatched;
            stCell.Style.Font.FontSize = 9;
            stCell.Style.Font.FontColor = !checkMismatch ? MutedText : (isMismatched ? BadText : InText);
            stCell.Style.Fill.BackgroundColor = isMismatched ? BadCellBg : rowBg;
            stCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            stCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            stCell.Style.Border.TopBorder = XLBorderStyleValues.Thin;
            stCell.Style.Border.TopBorderColor = BorderGrid;
            stCell.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
            stCell.Style.Border.BottomBorderColor = BorderGrid;
            stCell.Style.Border.RightBorder = XLBorderStyleValues.Medium;
            stCell.Style.Border.RightBorderColor = Navy;
        }

        // ---- Totals Footer Row ----
        var lastDataRow = firstDataRow + rowCount - 1;
        var totalRow = firstDataRow + Math.Max(rowCount, 1);
        if (rowCount == 0)
        {
            var emptyRange = ws.Range(firstDataRow, 1, firstDataRow, lastCol);
            emptyRange.Merge();
            emptyRange.Value = "No inventory records match the current filters.";
            emptyRange.Style.Font.Italic = true;
            emptyRange.Style.Font.FontColor = MutedText;
            emptyRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            emptyRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            ws.Row(firstDataRow).Height = 26;
        }

        ws.Row(totalRow).Height = 23;
        var totalLabel = ws.Range(totalRow, 1, totalRow, 4);
        totalLabel.Merge();
        totalLabel.Value = $"TOTAL ({rowCount} items)";
        totalLabel.Style.Font.Bold = true;
        totalLabel.Style.Font.FontColor = Navy;
        totalLabel.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        totalLabel.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

        for (var c = 1; c <= lastCol; c++)
        {
            var cell = ws.Cell(totalRow, c);
            cell.Style.Fill.BackgroundColor = TotalBg;
            cell.Style.Font.Bold = true;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cell.Style.Border.TopBorder = XLBorderStyleValues.Medium;
            cell.Style.Border.TopBorderColor = Navy;
            cell.Style.Border.BottomBorder = XLBorderStyleValues.Double;
            cell.Style.Border.BottomBorderColor = Navy;
            cell.Style.Border.LeftBorder = XLBorderStyleValues.Thin;
            cell.Style.Border.LeftBorderColor = BorderGrid;
            cell.Style.Border.RightBorder = XLBorderStyleValues.Thin;
            cell.Style.Border.RightBorderColor = BorderGrid;

            if (c >= 5 && c <= closingCol)
            {
                var letter = XLHelper.GetColumnLetterFromNumber(c);
                if (rowCount > 0)
                {
                    cell.FormulaA1 = $"SUM({letter}{firstDataRow}:{letter}{lastDataRow})";
                }
                else
                {
                    cell.Value = 0m;
                }
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                cell.Style.NumberFormat.Format = c >= firstDayCol && c <= lastDayCol
                    ? DailyNumFormat
                    : TotalNumFormat;
                if (c == totalInCol) cell.Style.Font.FontColor = InText;
                else if (c == totalOutCol) cell.Style.Font.FontColor = OutText;
                else cell.Style.Font.FontColor = Navy;
            }
        }

        ws.Cell(totalRow, fixedLeftCols).Style.Border.RightBorder = XLBorderStyleValues.Medium;
        ws.Cell(totalRow, fixedLeftCols).Style.Border.RightBorderColor = Navy;
        ws.Cell(totalRow, totalInCol).Style.Border.LeftBorder = XLBorderStyleValues.Medium;
        ws.Cell(totalRow, totalInCol).Style.Border.LeftBorderColor = Navy;

        var statusTotalCell = ws.Cell(totalRow, statusCol);
        statusTotalCell.Value = checkMismatch
            ? (mismatchCount > 0 ? $"{mismatchCount} diff" : "OK")
            : "";
        statusTotalCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        statusTotalCell.Style.Font.FontColor = mismatchCount > 0 ? BadText : InText;

        // Crisp outer frame around entire table (header through totals)
        var tableFrame = ws.Range(headTop, 1, totalRow, lastCol);
        tableFrame.Style.Border.OutsideBorder = XLBorderStyleValues.Medium;
        tableFrame.Style.Border.OutsideBorderColor = Navy;

        // ---- Legend Row ----
        var legendRow = totalRow + 2;
        ws.Row(legendRow).Height = 18;
        StyleLegendBadge(ws.Cell(legendRow, 1), "IN > 0", InBg, InText);
        ws.Cell(legendRow, 2).Value = "Inbound movement recorded on that day";
        ws.Cell(legendRow, 2).Style.Font.FontSize = 9;
        ws.Cell(legendRow, 2).Style.Font.FontColor = MutedText;

        StyleLegendBadge(ws.Cell(legendRow, 4), "OUT > 0", OutBg, OutText);
        ws.Cell(legendRow, 5).Value = "Outbound movement recorded on that day";
        ws.Cell(legendRow, 5).Style.Font.FontSize = 9;
        ws.Cell(legendRow, 5).Style.Font.FontColor = MutedText;

        if (checkMismatch)
        {
            var errBadgeCol = Math.Min(lastCol - 1, 9);
            StyleLegendBadge(ws.Cell(legendRow, errBadgeCol), "Mismatch", BadCellBg, BadText);
            ws.Cell(legendRow, errBadgeCol + 1).Value = "Closing stock differs from current balance";
            ws.Cell(legendRow, errBadgeCol + 1).Style.Font.FontSize = 9;
            ws.Cell(legendRow, errBadgeCol + 1).Style.Font.FontColor = MutedText;
        }

        // ---- Column widths ----
        ws.Column(1).Width = 13;
        ws.Column(2).Width = 34;
        ws.Column(3).Width = 8;
        ws.Column(4).Width = 12;
        ws.Column(5).Width = 11.5;
        for (var c = firstDayCol; c <= lastDayCol; c++)
        {
            ws.Column(c).Width = 7.2;
        }
        ws.Column(totalInCol).Width = 11.5;
        ws.Column(totalOutCol).Width = 11.5;
        ws.Column(closingCol).Width = 11.5;
        ws.Column(statusCol).Width = 18;

        // ---- Freeze panes + print layout ----
        ws.SheetView.Freeze(headSub, fixedLeftCols);
        ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        ws.PageSetup.PaperSize = XLPaperSize.A3Paper;
        ws.PageSetup.FitToPages(1, 0);
        ws.PageSetup.Margins.Left = 0.25;
        ws.PageSetup.Margins.Right = 0.25;
        ws.PageSetup.Margins.Top = 0.35;
        ws.PageSetup.Margins.Bottom = 0.35;
        ws.PageSetup.SetRowsToRepeatAtTop(headTop, headSub);
        ws.ShowGridLines = false;

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void StyleRightHeader(
        IXLWorksheet ws, int topRow, int subRow, int col, string title, XLColor bg)
    {
        var range = ws.Range(topRow, col, subRow, col);
        range.Merge();
        var cell = ws.Cell(topRow, col);
        cell.Value = title;
        cell.Style.Font.Bold = true;
        cell.Style.Font.FontColor = XLColor.White;
        cell.Style.Fill.BackgroundColor = bg;
        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        range.Style.Border.TopBorder = XLBorderStyleValues.Medium;
        range.Style.Border.TopBorderColor = Navy;
        range.Style.Border.BottomBorder = XLBorderStyleValues.Medium;
        range.Style.Border.BottomBorderColor = Navy;
        range.Style.Border.RightBorder = XLBorderStyleValues.Thin;
        range.Style.Border.RightBorderColor = XLColor.FromHtml("#3B5998");
    }

    private static void StyleLegendBadge(IXLCell cell, string text, XLColor bg, XLColor fg)
    {
        cell.Value = text;
        cell.Style.Font.Bold = true;
        cell.Style.Font.FontSize = 9;
        cell.Style.Font.FontColor = fg;
        cell.Style.Fill.BackgroundColor = bg;
        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        cell.Style.Border.OutsideBorderColor = fg;
    }
}
