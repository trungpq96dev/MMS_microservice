namespace MMS.MasterData.Features.Lookups;

/// <summary>
/// Một dòng cấu hình nghiệp vụ (bảng dbo.SystemConfig).
/// Các giá trị chốt ở docs/00_DECISIONS.md nằm ở đây thay vì hardcode trong code.
/// </summary>
public sealed class SystemConfigEntry
{
    public string   ConfigKey { get; set; } = string.Empty;
    public string   ConfigValue { get; set; } = string.Empty;
    public string   ValueType { get; set; } = "string";
    public string?  Description { get; set; }
    public DateTime UpdatedAt { get; set; }
    public int?     UpdatedBy { get; set; }
}
