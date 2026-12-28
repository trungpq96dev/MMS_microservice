namespace MMS.MasterData.Common;

/// <summary>
/// Policy MasterData dùng, và quyền trong DB mở được từng policy: có một quyền trong
/// danh sách là đủ. Admin đổi quyền của role trên màn Roles, không sửa code.
/// </summary>
public static class Policies
{
    public const string MasterDataRead  = "MasterData.Read";

    /// <summary>Import Excel dùng, qua MasterExcelControllerBase.</summary>
    public const string MasterDataWrite = "MasterData.Write";

    public const string MaterialsCreate = "Materials.Create";
    public const string MaterialsUpdate = "Materials.Update";

    public static readonly PolicyPermissionMap Permissions = new(
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            [MasterDataRead]  = ["Materials.View", "Categories.View", "Uoms.View", "Suppliers.View", "Warehouses.View", "Departments.View", "ShortageReasons.View"],
            [MasterDataWrite] = ["Departments.Create", "Departments.Update"],
            [MaterialsCreate] = ["Materials.Create"],
            [MaterialsUpdate] = ["Materials.Update"],
        });
}
