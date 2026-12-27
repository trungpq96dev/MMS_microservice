namespace MMS.BuildingBlocks;

/// <summary>
/// Chuyển tên cột sắp xếp do client gửi thành biểu thức SQL an toàn.
/// Chỉ chấp nhận cột nằm trong whitelist (spec 19.4: parameterized SQL,
/// nhưng ORDER BY không tham số hóa được nên phải whitelist).
/// </summary>
public static class SortWhitelist
{
    public static string Resolve(
        string? requested,
        IReadOnlyDictionary<string, string> allowed,
        string fallback,
        bool descending)
    {
        var column = !string.IsNullOrWhiteSpace(requested) && allowed.TryGetValue(requested.Trim(), out var mapped)
            ? mapped
            : fallback;

        return descending ? $"{column} DESC" : $"{column} ASC";
    }
}
