using System.Text.Json;
using System.Text.Json.Serialization;

namespace MMS.BuildingBlocks;

/// <summary>
/// Ghi mọi <see cref="DateTime"/> ra JSON kèm hậu tố Z.
///
/// Backend lưu giờ UTC, nhưng SQL Server trả DATETIME2 về với Kind là
/// Unspecified, nên System.Text.Json ghi ra chuỗi không có múi giờ và trình
/// duyệt đọc nó như giờ địa phương. Hệ quả là một phiên hết hạn lúc 15:28 hiện
/// trên tablet thành 08:28 — con số đó người dùng phải tin được, vì họ dựa vào
/// nó để biết còn bao lâu.
///
/// Đọc vào thì chuẩn hóa ngược lại về UTC, để một giá trị client gửi lên kèm
/// offset không bị hiểu thành giờ máy chủ.
/// </summary>
public sealed class UtcDateTimeConverter : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        ToUtc(reader.GetDateTime());

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options) =>
        writer.WriteStringValue(ToUtc(value).ToString("yyyy-MM-ddTHH:mm:ss.fffZ"));

    internal static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc   => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _                  => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}

/// <summary>Cùng quy tắc cho giá trị có thể null.</summary>
public sealed class NullableUtcDateTimeConverter : JsonConverter<DateTime?>
{
    public override DateTime? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.Null ? null : UtcDateTimeConverter.ToUtc(reader.GetDateTime());

    public override void Write(Utf8JsonWriter writer, DateTime? value, JsonSerializerOptions options)
    {
        if (value is null)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStringValue(
            UtcDateTimeConverter.ToUtc(value.Value).ToString("yyyy-MM-ddTHH:mm:ss.fffZ"));
    }
}
