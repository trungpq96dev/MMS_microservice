namespace MMS.Requisition.Features.IssueRequests;

/// <summary>
/// Phân luồng xử lý vật tư theo Material Master (v2 Mục 3.5):
///   - Normal  : luồng chuẩn Leader -> GPS -> Picking -> Issue.
///   - Paint   : luồng riêng vào Paint Warehouse (không đi quy trình Picking GPS thông thường).
///   - Special : áp dụng quy tắc kho đích / đóng gói / kiểm soát đặc biệt.
/// </summary>
public static class MaterialRoutingTypes
{
    public const string Normal  = "Normal";
    public const string Paint   = "Paint";
    public const string Special = "Special";

    public static readonly IReadOnlyList<string> All = [Normal, Paint, Special];

    public static string Label(string? type) => type switch
    {
        Paint   => "Paint Material (Paint Warehouse)",
        Special => "Special Material",
        _       => "Standard Material (Standard GPS)",
    };
}
