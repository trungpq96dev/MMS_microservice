namespace MMS.MasterData.Features.Warehouses;

/// <summary>Loại kho, khớp CK_Warehouses_Type trong database (spec 2.1).</summary>
public static class WarehouseTypes
{
    public const string Gps     = "GPS";
    public const string Paint   = "Paint";
    public const string Special = "Special";
    public const string Other   = "Other";

    public static readonly IReadOnlyList<string> All = [Gps, Paint, Special, Other];
}
