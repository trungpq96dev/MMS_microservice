namespace MMS.MasterData.Features.ShortageReasons;

/// <summary>
/// Lý do thiếu hàng (bảng dbo.ShortageReasons).
/// Dùng chung cho màn Picking (Issuing) và Receiving: dòng lấy/nhận không đủ
/// số lượng kế hoạch phải chọn một lý do ở đây mới coi là đã xử lý.
/// </summary>
public sealed class ShortageReason
{
    public int      Id { get; set; }
    public string   Code { get; set; } = string.Empty;

    /// <summary>Nhãn tiếng Anh hiển thị trên combobox.</summary>
    public string   NameEn { get; set; } = string.Empty;

    /// <summary>Nhãn tiếng Việt, dùng cho phiếu in và người dùng kho.</summary>
    public string   NameVi { get; set; } = string.Empty;

    /// <summary>Picking | Receiving | Both - quyết định lý do hiện ở màn nào.</summary>
    public string   Scope { get; set; } = ShortageReasonScopes.Both;

    public int      SortOrder { get; set; }
    public bool     IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>Các phạm vi áp dụng hợp lệ của lý do thiếu hàng.</summary>
public static class ShortageReasonScopes
{
    public const string Picking   = "Picking";
    public const string Receiving = "Receiving";
    public const string Both      = "Both";

    public static readonly string[] All = [Picking, Receiving, Both];

    public static bool IsValid(string? scope) =>
        scope is not null && All.Contains(scope, StringComparer.Ordinal);
}
