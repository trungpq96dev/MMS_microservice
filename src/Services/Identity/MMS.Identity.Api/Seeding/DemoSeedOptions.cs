namespace MMS.Identity.Seeding;

/// <summary>
/// Cấu hình seed tài khoản demo (section "DemoUsers").
/// Mật khẩu demo đến từ configuration chứ không nằm trong script SQL (spec 23, 25.18).
/// </summary>
public sealed class DemoSeedOptions
{
    public const string SectionName = "DemoUsers";

    /// <summary>Giá trị placeholder mà script 13 ghi vào PasswordHash.</summary>
    public string Placeholder { get; set; } = "!SEED!";

    /// <summary>Mật khẩu áp cho mọi tài khoản demo chưa được seed.</summary>
    public string DefaultPassword { get; set; } = string.Empty;

    /// <summary>Bật/tắt seed; chỉ nên bật ở Development.</summary>
    public bool Enabled { get; set; }
}
