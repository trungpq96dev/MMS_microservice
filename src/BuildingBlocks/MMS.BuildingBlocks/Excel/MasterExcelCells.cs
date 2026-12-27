using System.Globalization;

namespace MMS.BuildingBlocks;

/// <summary>Đọc ô Excel; sai định dạng thì ném lỗi để dòng đó bị ghi nhận là hỏng.</summary>
public static class MasterExcelCells
{
    public static string? GetText(MasterExcelRow row, string col) =>
        row.Values.TryGetValue(col, out var val) && !string.IsNullOrWhiteSpace(val)
            ? val.Trim()
            : null;

    public static string RequireText(MasterExcelRow row, string col, string label) =>
        GetText(row, col) ?? throw new InvalidOperationException($"Missing {label} ({col}).");

    public static bool ParseBool(MasterExcelRow row, string col, bool defaultValue)
    {
        var raw = GetText(row, col);
        if (string.IsNullOrWhiteSpace(raw)) return defaultValue;

        return raw.ToLowerInvariant() switch
        {
            "1" or "true" or "yes" or "y" or "có" or "co" or "x" => true,
            "0" or "false" or "no" or "n" or "không" or "khong"  => false,
            _ => throw new InvalidOperationException($"Invalid value '{raw}' in column {col} (expected 1/0 or true/false)."),
        };
    }

    public static int ParseInt(MasterExcelRow row, string col, int defaultValue)
    {
        var raw = GetText(row, col);
        if (string.IsNullOrWhiteSpace(raw)) return defaultValue;
        if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i)) return i;
        if (decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) && d == Math.Truncate(d)) return (int)d;
        throw new InvalidOperationException($"Value '{raw}' in column {col} is not a valid integer.");
    }

    /// <summary>
    /// Đọc 1/0 nhưng trả <c>null</c> khi ô trống hoặc cột không có.
    ///
    /// Khác <see cref="ParseBool(MasterExcelRow, string, bool)"/> ở đúng một
    /// điều, và điều đó là cả vấn đề của B14: "người dùng không gửi" không
    /// được quy thành "người dùng muốn giá trị mặc định".
    /// </summary>
    public static bool? ParseNullableBool(MasterExcelRow row, string col)
    {
        var raw = GetText(row, col);
        if (string.IsNullOrWhiteSpace(raw)) return null;

        return ParseBool(row, col, false);
    }

    /// <summary>Ngày yyyy-MM-dd; ô trống ra <c>null</c>.</summary>
    public static DateTime? ParseNullableDate(MasterExcelRow row, string col)
    {
        var raw = GetText(row, col);
        if (string.IsNullOrWhiteSpace(raw)) return null;

        if (DateTime.TryParse(
                raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return parsed.Date;
        }

        throw new InvalidOperationException(
            $"Value '{raw}' in column {col} is not a valid date (expected yyyy-MM-dd).");
    }

    public static decimal? ParseNullableDecimal(MasterExcelRow row, string col)
    {
        var raw = GetText(row, col);
        if (string.IsNullOrWhiteSpace(raw)) return null;
        if (decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var d)) return d;
        throw new InvalidOperationException($"Value '{raw}' in column {col} is not a valid number.");
    }
}
