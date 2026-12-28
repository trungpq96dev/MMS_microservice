namespace MMS.Warehouse.Features.Picking;

/// <summary>Kiểu một lần quét: theo kiện hay nhập số lẻ (spec 7.4).</summary>
public static class PickingScanTypes
{
    public const string Package = "Package";
    public const string Loose   = "Loose";

    public static string Label(string type) => type switch
    {
        Package => "Package Scan",
        Loose   => "Loose Entry",
        _       => type,
    };
}

/// <summary>Phiên picking kết thúc theo kiểu nào (OQ-06).</summary>
public static class PickingReleaseTypes
{
    /// <summary>Đã Complete Issue.</summary>
    public const string Completed = "Completed";

    /// <summary>Chính người đang giữ tự thả.</summary>
    public const string Released = "Released";

    /// <summary>GPS hoặc Admin cưỡng chế, bắt buộc có lý do.</summary>
    public const string ForceReleased = "ForceReleased";

    /// <summary>Hết hạn, job nền thu hồi.</summary>
    public const string AutoReleased = "AutoReleased";

    public static string Label(string type) => type switch
    {
        Completed     => "Completed",
        Released      => "Released by Holder",
        ForceReleased => "Force Released",
        AutoReleased  => "Auto-Released (Expired)",
        _             => type,
    };
}
