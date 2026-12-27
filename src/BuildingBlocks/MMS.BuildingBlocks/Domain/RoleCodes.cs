namespace MMS.BuildingBlocks;

/// <summary>
/// Mã role, khớp đúng cột Roles.Code trong database (spec 2.2).
/// Dùng hằng số thay vì enum để tránh lệch giữa DB, JWT claim và code.
/// </summary>
public static class RoleCodes
{
    public const string Admin            = "Admin";
    public const string Requester        = "Requester";
    public const string Leader           = "Leader";
    public const string Gps              = "GPS";
    public const string WarehouseManager = "WarehouseManager";
    public const string WarehouseStaff   = "WarehouseStaff";
    public const string Buyer            = "Buyer";
    public const string Accounting       = "Accounting";
    public const string Pm               = "PM";
    public const string Viewer           = "Viewer";

    public static readonly IReadOnlyList<string> All =
    [
        Admin, Requester, Leader, Gps, WarehouseManager, WarehouseStaff, Buyer, Accounting, Pm, Viewer
    ];
}
