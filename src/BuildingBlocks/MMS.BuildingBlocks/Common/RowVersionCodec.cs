namespace MMS.BuildingBlocks;

/// <summary>
/// Chuyển cột SQL ROWVERSION giữa byte[] (DB) và base64 (JSON).
/// Client gửi lại đúng chuỗi đã nhận để phát hiện sửa đồng thời (QĐ-03).
/// </summary>
public static class RowVersionCodec
{
    public static string Encode(byte[]? rowVersion) =>
        rowVersion is null or { Length: 0 } ? string.Empty : Convert.ToBase64String(rowVersion);

    public static byte[] Decode(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new BusinessRuleException(
                ErrorCodes.ConcurrencyConflict,
                "Missing rowVersion. Please refresh the data and try again.");
        }

        try
        {
            return Convert.FromBase64String(value);
        }
        catch (FormatException)
        {
            throw new BusinessRuleException(
                ErrorCodes.ConcurrencyConflict,
                "Invalid rowVersion. Please refresh the data and try again.");
        }
    }
}
